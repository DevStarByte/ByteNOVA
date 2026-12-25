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

    readonly Dictionary<Bubble, Dictionary<string, AsteroidField>> _byBubble = new();
    Dictionary<string, AsteroidField> _fields => In(WorldOrigin.Main);
    Dictionary<string, AsteroidField> In(Bubble b) => _byBubble.TryGetValue(b, out var d) ? d : _byBubble[b] = new();
    readonly Dictionary<string, BeltDefinition> _belts = new();
    (Bubble For, FieldSpec Spec, Task<(RockLayout Layout, RockField? Rocks, AsteroidField.Prepared Prepared)> Job)? _job;

    /// <summary>Fields in the main scene by id, finished or still being put in.</summary>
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
        // Startup: a field the session begins in must be solid before the first tick (a loading screen's work).
        foreach (var spec in Map.FieldsNear(WorldOrigin.Offset, 20_000)) Add(WorldOrigin.Main, spec, AsteroidField.Prepare(spec.Id, Map.Layout(spec), AsteroidField.UnitPoints()), Map.Field(spec.Id), streamed: false);
    }

    BeltDefinition Belt(string path)
    {
        if (!_belts.TryGetValue(path, out var belt)) _belts[path] = belt = BeltDefinition.FromJson(FileAccess.GetFileAsString(path), path);
        return belt;
    }

    /// <summary>Within the streaming range of any player: a ship here gets full physics.</summary>
    public bool IsLoaded(UniversePosition p) => Map.IsLoaded(p, WorldOrigin.NearestOffset(p));
    /// <summary>A field's rock state, loaded or not (ask each time; don't keep it across unloads).</summary>
    public RockField? Field(string fieldId) => Map.Field(fieldId);
    public UniversePosition RockPosition(string fieldId, int index) => Map.RockPosition(fieldId, index);
    public IEnumerable<string> FieldsNear(UniversePosition p, double radiusM) => Map.FieldsNear(p, radiusM).Select(s => s.Id);
    /// <summary>This field's nodes in every bubble that has it (two groups of players can be near the same rocks).</summary>
    public IEnumerable<AsteroidField> Nodes(string fieldId) => _byBubble.Values.Select(d => d.GetValueOrDefault(fieldId)).OfType<AsteroidField>();
    /// <summary>Every field node in play, in any bubble.</summary>
    public IEnumerable<AsteroidField> AllNodes => _byBubble.Values.SelectMany(d => d.Values);
    /// <summary>The field node if it's in the main scene.</summary>
    public AsteroidField? Node(string fieldId) => _fields.GetValueOrDefault(fieldId);

    public override void _PhysicsProcess(double delta)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<(Bubble Bubble, FieldSpec Spec)> load = new();
        foreach (var bubble in WorldOrigin.All)
        {
            if (Origin.FocusOf(bubble) is not { } focus) continue;
            var (near, unload) = Map.Update(Origin.UniverseOf(focus), In(bubble).Keys);
            foreach (var id in unload) Remove(bubble, id);
            load.AddRange(near.Select(s => (bubble, s)));
        }
        if (_job is { } job && job.Job.IsCompleted)
        {
            _job = null;
            // The player may have moved on while it was drawn (a long-range jump passing through): only add what's still wanted.
            if (job.Job.IsCompletedSuccessfully && WorldOrigin.All.Contains(job.For) && !In(job.For).ContainsKey(job.Spec.Id) && Origin.FocusOf(job.For) is { } still
                && job.Spec.Center.DistanceTo(Origin.UniverseOf(still)) - job.Spec.BoundM <= Map.Data.UnloadM)
            {
                var (layout, rocks, prepared) = job.Job.Result;
                Add(job.For, job.Spec, prepared, Map.Adopt(job.Spec, layout, rocks), streamed: true); // rock state already held (deltas) wins
            }
            else if (job.Job.Exception is { } ex) GD.PushError($"[sectors] {job.Spec.Id}: {ex.InnerException?.Message ?? ex.Message}");
        }
        // One field at a time, drawn and prepared off the main thread; the next starts once the last is solid.
        if (_job == null && AllNodes.All(f => f.Complete) && load.Count > 0)
        {
            // Nearest first, whoever it is near to.
            var (bubble, next) = load.MinBy(l => l.Spec.Center.DistanceTo(l.Bubble.Offset) - l.Spec.BoundM);
            var unit = AsteroidField.UnitPoints();
            var belt = next.Belt == "" ? null : Belt(next.Belt); // file access stays on the main thread (cached)
            _job = (bubble, next, Task.Run(() =>
            {
                var layout = RockLayout.Generate(next);
                var rocks = belt == null ? null : new RockField(belt, next.Seed, layout.Volumes());
                return (layout, rocks, AsteroidField.Prepare(next.Id, layout, unit));
            }));
        }
        MaxTickMs = Math.Max(MaxTickMs, clock.Elapsed.TotalMilliseconds); // fields being put in time their own ticks
    }

    void Add(Bubble bubble, FieldSpec spec, AsteroidField.Prepared prepared, RockField? rocks, bool streamed)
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
        In(bubble)[spec.Id] = field;
        (bubble.IsMain ? this : bubble.Root).AddChild(field);
        field.GlobalPosition = WorldOrigin.ToWorld(spec.Center, bubble);
        if (!streamed && !field.Complete) throw new InvalidOperationException("a startup field must be complete at once");
    }

    /// <summary>A bubble is closing: its rocks go with it.</summary>
    public void Drop(Bubble bubble)
    {
        foreach (var id in In(bubble).Keys.ToList()) Remove(bubble, id);
        _byBubble.Remove(bubble);
    }

    /// <summary>A field node moved to another bubble with the player it is nearest to: the first bubble loads its own again if it needs one.</summary>
    public void Moved(AsteroidField field, Bubble from, Bubble to)
    {
        if (In(from).GetValueOrDefault(field.FieldId) != field) return; // a station's own debris
        In(from).Remove(field.FieldId);
        In(to)[field.FieldId] = field;
    }

    void Remove(Bubble bubble, string id)
    {
        var field = In(bubble)[id];
        bool last = Nodes(id).Count() == 1;
        if (last) SectorUnloaded?.Invoke(id); // before anything is freed
        In(bubble).Remove(id);
        Origin.Release(field); // it may be parked: forget it there too
        field.QueueFree();
        if (last) Map.Release(id);
        GD.Print($"[sectors] unloaded {id}");
    }
}
