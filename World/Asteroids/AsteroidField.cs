using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.World.Asteroids;

/// <summary>
/// An asteroid field. Each rock is drawn through one MultiMesh and is solid: a convex collider built from the same
/// stretched mesh (ships bounce off and take impact damage), plus a conservative sphere obstacle that stops rounds.
/// Streamed fields (TD-084) come from <see cref="Universe.SectorStreamer"/> with their rocks prepared on a worker thread
/// and are put into the scene a few rocks at a time within a per-tick budget; a field placed in a scene (a station's
/// debris) builds itself from its exports at once.
/// </summary>
public partial class AsteroidField : MultiMeshInstance3D
{
    [Export] public int Count { get; set; } = 600;
    [Export] public float Radius { get; set; } = 4000f;
    [Export] public float ClearRadius { get; set; } = 200f;
    [Export] public float MinSize { get; set; } = 3f;
    [Export] public float MaxSize { get; set; } = 90f;
    [Export] public ulong Seed { get; set; } = 1337;
    [Export] public Material? RockMaterial { get; set; }
    /// <summary>Off for a field that rides on something else (a station's anchor moves it; the floating origin must not too).</summary>
    [Export] public bool FloatingOrigin { get; set; } = true;
    /// <summary>Key for this field's rocks in the world save (streamed fields).</summary>
    public string FieldId { get; private set; } = "";

    /// <summary>What each rock holds and how much has been cut (TD-073); null if the field isn't mineable. Outlives the node (TD-084).</summary>
    public Simulation.Mining.RockField? Rocks { get; private set; }

    public const string Group = "asteroid_fields";

    /// <summary>Main-thread time a streamed field may spend putting rocks into the scene per physics tick, ms.</summary>
    public const double BudgetMs = 2.0;

    /// <summary>Everything about a field's rocks that can be worked out off the main thread.</summary>
    public sealed class Prepared
    {
        public required string Id { get; init; }
        public required Transform3D[] Transforms { get; init; }
        public required Vector3[][] Hulls { get; init; }
        public required Obstacle[] Obstacles { get; init; }
        public required Obstacle[] Bounds { get; init; }
        /// <summary>Worker-thread time to prepare, ms.</summary>
        public double WorkerMs { get; init; }
    }

    static Vector3[]? _unitPoints;
    static SphereMesh? _unitMesh;

    /// <summary>Unit sphere rocks are drawn and hulled from; call on the main thread before preparing off it.</summary>
    public static Vector3[] UnitPoints()
    {
        _unitMesh ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6 };
        return _unitPoints ??= new HashSet<Vector3>(_unitMesh.GetFaces()).ToArray();
    }

    /// <summary>Thread-safe: transforms, hull points (rotation and scale baked in: physics shapes can't take non-uniform scale) and obstacles.</summary>
    public static Prepared Prepare(string id, RockLayout layout, Vector3[] unitPoints)
    {
        var clock = Stopwatch.StartNew();
        int n = layout.Positions.Length;
        var transforms = new Transform3D[n];
        var hulls = new Vector3[n][];
        var obstacles = new Obstacle[n];
        var bounds = new Obstacle[n];
        for (int i = 0; i < n; i++)
        {
            var p = layout.Positions[i];
            var s = layout.Scales[i];
            var q = layout.Rotations[i];
            var shape = new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)).Scaled(new Vector3(s.X, s.Y, s.Z));
            transforms[i] = new Transform3D(shape, new Vector3(p.X, p.Y, p.Z));
            var points = new Vector3[unitPoints.Length];
            for (int k = 0; k < points.Length; k++) points[k] = shape * unitPoints[k];
            hulls[i] = points;
            obstacles[i] = new Obstacle(p, MathF.Min(s.X, MathF.Min(s.Y, s.Z)));
            bounds[i] = new Obstacle(p, MathF.Max(s.X, MathF.Max(s.Y, s.Z)));
        }
        return new Prepared { Id = id, Transforms = transforms, Hulls = hulls, Obstacles = obstacles, Bounds = bounds, WorkerMs = clock.Elapsed.TotalMilliseconds };
    }

    Prepared? _prepared;
    readonly List<CollisionShape3D> _colliders = new();
    Obstacle[] _obstacles = Array.Empty<Obstacle>();
    Obstacle[] _bounds = Array.Empty<Obstacle>();
    (float Obstacle, float Bound)[] _radii = Array.Empty<(float, float)>();
    StaticBody3D _body = null!;
    int _built;
    bool _streamed;
    List<double>? _tickLog;

    /// <summary>Round stoppers relative to the field, one per rock (smallest-axis radius: rounds may graze elongated tips).</summary>
    public IReadOnlyList<Obstacle> LocalObstacles => _obstacles;
    /// <summary>Same rocks with their largest-axis radius: what pilots must steer clear of.</summary>
    public IReadOnlyList<Obstacle> LocalBounds => _bounds;

    /// <summary>Every rock is drawn and solid.</summary>
    public bool Complete => _prepared != null && _built == _prepared.Transforms.Length;
    /// <summary>Raised once when the last rock is in (a streamed field announces itself loaded then).</summary>
    public event Action<AsteroidField>? Completed;
    /// <summary>Main-thread cost of putting this field into the scene: total, worst tick (ms), and the ticks it took.</summary>
    public (double TotalMs, double MaxTickMs, int Ticks) MainThread { get; private set; }

    /// <summary>A streamed field: call before adding it to the tree.</summary>
    /// <param name="budgeted">Put in a few rocks per tick (streamed while flying) or all at once (session start).</param>
    /// <param name="tickLog">Receives the main-thread ms of every tick spent putting rocks in.</param>
    public void Init(Prepared prepared, Simulation.Mining.RockField? rocks, Material? material, bool budgeted, List<double>? tickLog = null)
    {
        _tickLog = tickLog;
        _prepared = prepared;
        FieldId = prepared.Id;
        Rocks = rocks;
        RockMaterial = material;
        _streamed = budgeted;
    }

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        if (FloatingOrigin) AddToGroup(Universe.WorldOrigin.Group);
        // A scene-placed field draws its own layout from its exports, at once (scene load time).
        _prepared ??= Prepare(Name, RockLayout.Generate(new FieldSpec(Name, "", default, Count, Radius, ClearRadius, MinSize, MaxSize, Seed)), UnitPoints());
        UnitPoints();
        _obstacles = _prepared.Obstacles.ToArray();
        _bounds = _prepared.Bounds.ToArray();
        _radii = _obstacles.Zip(_bounds, (o, b) => (o.Radius, b.Radius)).ToArray();
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _unitMesh, InstanceCount = _prepared.Transforms.Length, VisibleInstanceCount = 0 };
        MaterialOverride = RockMaterial ?? new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.33f, 0.3f), Roughness = 0.95f };
        _body = new StaticBody3D { Name = "Colliders" };
        AddChild(_body);
        if (!_streamed) Build(double.PositiveInfinity); // a streamed field starts on its own tick, apart from the streamer's work
        SetPhysicsProcess(!Complete);
    }

    public override void _PhysicsProcess(double delta)
    {
        Build(BudgetMs);
        if (Complete) SetPhysicsProcess(false);
    }

    /// <summary>Puts rocks into the scene until the budget is spent (at least one rock per call).</summary>
    void Build(double budgetMs)
    {
        var clock = Stopwatch.StartNew();
        var p = _prepared!;
        int before = _built;
        while (_built < p.Transforms.Length && (_built == before || clock.Elapsed.TotalMilliseconds < budgetMs))
        {
            int i = _built++;
            var collider = new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = p.Hulls[i] }, Position = p.Transforms[i].Origin };
            _body.AddChild(collider);
            _colliders.Add(collider);
            Multimesh.SetInstanceTransform(i, p.Transforms[i]);
            RefreshRock(i);
        }
        Multimesh.VisibleInstanceCount = _built;
        double ms = clock.Elapsed.TotalMilliseconds;
        MainThread = (MainThread.TotalMs + ms, Math.Max(MainThread.MaxTickMs, ms), MainThread.Ticks + 1);
        _tickLog?.Add(ms);
        if (Complete)
        {
            p.Hulls.AsSpan().Clear(); // the shapes hold their points now
            Completed?.Invoke(this);
        }
    }

    /// <summary>
    /// Shows a rock's depletion: it shrinks with the mass left (∝ size³), and when cut away entirely its collider and
    /// round stopper go too. shortcut: a part-cut rock keeps its full collider until it is gone.
    /// </summary>
    public void RefreshRock(int index)
    {
        if (Rocks == null || index < 0 || index >= _built) return;
        var rock = Rocks.Rocks[index];
        var t = _prepared!.Transforms[index];
        Multimesh.SetInstanceTransform(index, new Transform3D(t.Basis.Scaled(Vector3.One * rock.SizeScale), t.Origin));
        _colliders[index].Disabled = rock.Depleted;
        _obstacles[index] = _obstacles[index] with { Radius = rock.Depleted ? 0f : _radii[index].Obstacle };
        _bounds[index] = _bounds[index] with { Radius = rock.Depleted ? 0f : _radii[index].Bound };
    }

    /// <summary>The rock is in the scene and has a live collider.</summary>
    public bool IsSolid(int index) => index >= 0 && index < _built && !_colliders[index].Disabled;

    public void RefreshAll()
    {
        if (Rocks == null) return;
        for (int i = 0; i < _built; i++) RefreshRock(i);
    }
}
