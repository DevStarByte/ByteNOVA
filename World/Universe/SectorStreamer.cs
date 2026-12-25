using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Asteroids;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// Streams the system's asteroid fields by place (TD-084). Fields whose edge comes within <see cref="SectorData.LoadM"/>
/// of the player are drawn and prepared on a worker thread (one at a time, nearest first), then put into the scene within
/// a per-tick budget; beyond <see cref="SectorData.UnloadM"/> they are freed. Rock state lives in <see cref="Map"/>
/// and outlives the nodes, so a cut rock stays cut. Ships are not this node's business (agent LOD, TD-087).
/// A sector is one field: its id is the field id.
/// </summary>
public partial class SectorStreamer : Node, Simulation.Agents.ISectorQuery
{
    public const string GroupName = "sector_streamer";

    [Export] public string DataPath { get; set; } = "res://Data/Sectors/halden_sectors.json";
    [Export] public Material? RockMaterial { get; set; }
    [Export] public WorldOrigin Origin { get; set; } = null!;

    public SectorMap Map { get; private set; } = null!;

    /// <summary>A field is in the scene with every rock solid.</summary>
    public event Action<string>? SectorLoaded;
    /// <summary>A field is about to leave the scene (raised before anything is freed).</summary>
    public event Action<string>? SectorUnloaded;

    readonly Dictionary<string, AsteroidField> _fields = new();
    readonly Dictionary<string, BeltDefinition> _belts = new();
    (FieldSpec Spec, Task<(RockLayout Layout, RockField? Rocks, AsteroidField.Prepared Prepared)> Job)? _job;
    UniversePosition _player;

    /// <summary>Fields in the scene by id, finished or still being put in.</summary>
    public IReadOnlyDictionary<string, AsteroidField> Loaded => _fields;
    /// <summary>Worst main-thread time one tick of streaming has cost so far, ms (the no-hitch measure).</summary>
    public double MaxTickMs { get; private set; }
    /// <summary>Main-thread ms of every tick a field spent going into the scene (the streamer's own ticks are in <see cref="MaxTickMs"/>).</summary>
    public readonly List<double> BuildTicks = new();
    /// <summary>Start measuring afresh (a test's flight).</summary>
    public void ResetTiming() { MaxTickMs = 0; LoadLog.Clear(); BuildTicks.Clear(); }
    /// <summary>Per loaded field: worker ms, main-thread total ms, worst tick ms, ticks.</summary>
    public readonly List<(string Id, int Rocks, double WorkerMs, double MainMs, double MaxTickMs, int Ticks)> LoadLog = new();

    public override void _EnterTree() => AddToGroup(GroupName);

    public override void _Ready()
    {
        Map = new SectorMap(SectorData.FromJson(FileAccess.GetFileAsString(DataPath), DataPath), Belt);
        _player = WorldOrigin.Offset; // the session starts at the engine origin (the player's nodes may not be ready yet)
        // Startup: a field the session begins in must be solid before the first tick (a loading screen's work).
        foreach (var spec in Map.FieldsNear(_player, 20_000)) Add(spec, AsteroidField.Prepare(spec.Id, Map.Layout(spec), AsteroidField.UnitPoints()), Map.Field(spec.Id), streamed: false);
    }

    BeltDefinition Belt(string path)
    {
        if (!_belts.TryGetValue(path, out var belt)) _belts[path] = belt = BeltDefinition.FromJson(FileAccess.GetFileAsString(path), path);
        return belt;
    }

    UniversePosition Here() => Origin.UniverseOf(Origin.Focus);

    /// <summary>Within the streaming bubble around the player: a ship here gets full physics.</summary>
    public bool IsLoaded(UniversePosition p) => Map.IsLoaded(p, _player);
    /// <summary>A field's rock state, loaded or not (ask each time; don't keep it across unloads).</summary>
    public RockField? Field(string fieldId) => Map.Field(fieldId);
    public UniversePosition RockPosition(string fieldId, int index) => Map.RockPosition(fieldId, index);
    public IEnumerable<string> FieldsNear(UniversePosition p, double radiusM) => Map.FieldsNear(p, radiusM).Select(s => s.Id);
    /// <summary>The field node if it's in the scene.</summary>
    public AsteroidField? Node(string fieldId) => _fields.GetValueOrDefault(fieldId);

    public override void _PhysicsProcess(double delta)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _player = Here();
        var (load, unload) = Map.Update(_player, _fields.Keys);
        foreach (var id in unload) Remove(id);
        if (_job is { } job && job.Job.IsCompleted)
        {
            _job = null;
            // The player may have moved on while it was drawn (a long-range jump passing through): only add what's still wanted.
            if (job.Job.IsCompletedSuccessfully && job.Spec.Center.DistanceTo(_player) - job.Spec.BoundM <= Map.Data.UnloadM)
            {
                var (layout, rocks, prepared) = job.Job.Result;
                Add(job.Spec, prepared, Map.Adopt(job.Spec, layout, rocks), streamed: true); // rock state already held (deltas) wins
            }
            else if (job.Job.Exception is { } ex) GD.PushError($"[sectors] {job.Spec.Id}: {ex.InnerException?.Message ?? ex.Message}");
        }
        // One field at a time, drawn and prepared off the main thread; the next starts once the last is solid.
        if (_job == null && _fields.Values.All(f => f.Complete) && load.FirstOrDefault(s => !_fields.ContainsKey(s.Id)) is { } next)
        {
            var unit = AsteroidField.UnitPoints();
            var belt = next.Belt == "" ? null : Belt(next.Belt); // file access stays on the main thread (cached)
            _job = (next, Task.Run(() =>
            {
                var layout = RockLayout.Generate(next);
                var rocks = belt == null ? null : new RockField(belt, next.Seed, layout.Volumes());
                return (layout, rocks, AsteroidField.Prepare(next.Id, layout, unit));
            }));
        }
        MaxTickMs = Math.Max(MaxTickMs, clock.Elapsed.TotalMilliseconds); // fields being put in time their own ticks
    }

    void Add(FieldSpec spec, AsteroidField.Prepared prepared, RockField? rocks, bool streamed)
    {
        var field = new AsteroidField { Name = spec.Id.Replace('.', '_') };
        field.Init(prepared, rocks, RockMaterial, budgeted: streamed, streamed ? BuildTicks : null);
        field.Completed += f =>
        {
            var (total, max, ticks) = f.MainThread;
            MaxTickMs = Math.Max(MaxTickMs, max);
            LoadLog.Add((spec.Id, prepared.Transforms.Length, prepared.WorkerMs, total, max, ticks));
            GD.Print($"[sectors] loaded {spec.Id}: {prepared.Transforms.Length} rocks, worker {prepared.WorkerMs:F1} ms, main thread {total:F1} ms over {ticks} ticks (worst {max:F2} ms)");
            SectorLoaded?.Invoke(spec.Id);
        };
        _fields[spec.Id] = field;
        AddChild(field);
        field.GlobalPosition = WorldOrigin.ToWorld(spec.Center);
        if (!streamed && !field.Complete) throw new InvalidOperationException("a startup field must be complete at once");
    }

    void Remove(string id)
    {
        var field = _fields[id];
        SectorUnloaded?.Invoke(id); // before anything is freed
        _fields.Remove(id);
        Origin.Release(field); // it may be parked: forget it there too
        field.QueueFree();
        Map.Release(id);
        GD.Print($"[sectors] unloaded {id}");
    }
}
