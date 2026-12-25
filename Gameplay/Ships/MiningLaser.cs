using System.Linq;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.World.Asteroids;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The player's mining laser and rock scanner (TD-073). Finds the rock on the nose line: within the laser's range in
/// Mining mode, within <see cref="ScanRangeM"/> in Scan mode. In Mining mode with the trigger held, the ship state's cut
/// rate frees rock each tick and the yield goes into the hold; in Scan mode, holding a rock on the nose for
/// <see cref="ScanDwellS"/> measures its composition.
/// </summary>
public partial class MiningLaser : Node3D
{
    public const float ScanRangeM = 5000f;
    public const float ScanDwellS = 1f;

    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public World.Economy.EconomyWorld Economy { get; set; } = null!;

    public readonly record struct Target(AsteroidField Field, int Index, float DistanceM);

    /// <summary>The rock on the nose line, if any (Mining or Scan mode).</summary>
    public Target? Aimed { get; private set; }
    /// <summary>What went into the hold last tick, kg/s (all commodities).</summary>
    public double LoadedKgPerS { get; private set; }
    /// <summary>Everything loaded so far this session, kg (diagnostics).</summary>
    public double LoadedKg { get; private set; }

    MeshInstance3D _beam = null!;
    Target? _dwelling;
    float _dwellS;

    public override void _Ready()
    {
        _beam = new MeshInstance3D
        {
            TopLevel = true,
            Visible = false,
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 1f, RadialSegments = 6 },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.4f, 1f, 0.5f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_beam);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(Ship)) { Aimed = null; _dwelling = null; _beam.Visible = false; LoadedKgPerS = 0; return; } // its hull is being swapped, freed or the session is closing
        float dt = (float)delta;
        var state = Ship.State;
        LoadedKgPerS = 0;
        if (state == null) { Aimed = null; _beam.Visible = false; return; }
        var laser = state.MiningLaser;
        float range = state.Mode switch { ShipMode.Mining => laser?.RangeM ?? 0f, ShipMode.Scan => ScanRangeM, _ => 0f };
        var muzzle = laser != null && state.Mode == ShipMode.Mining ? Ship.GlobalTransform * ToGodot(state.MountPosition(MiningSlot(state))) : Ship.GlobalPosition;
        var dir = -Ship.GlobalBasis.Z;
        Aimed = range > 0f ? FindRock(muzzle, dir, range, World.Universe.WorldOrigin.Of(Ship)) : null;

        if (state.Mode == ShipMode.Scan && Aimed is { } scanned)
        {
            _dwellS = _dwelling is { } d && d.Field == scanned.Field && d.Index == scanned.Index ? _dwellS + dt : 0f;
            _dwelling = scanned;
            if (_dwellS >= ScanDwellS) scanned.Field.Rocks!.MarkScanned(scanned.Index);
        }
        else _dwelling = null;

        bool cutting = state.LaserCutKgPerS > 0f;
        if (cutting && Aimed is { } target && dt > 0f && !Networking.NetSession.IsClient) // a client's cut is made on the host
        {
            var loaded = target.Field.Rocks!.Cut(target.Index, state.LaserCutKgPerS * dt, state.Cargo, Economy.Data.Commodity);
            double kg = loaded.Values.Sum();
            LoadedKgPerS = kg / dt;
            LoadedKg += kg;
            foreach (var node in Sectors?.Nodes(target.Field.FieldId) ?? new[] { target.Field }) node.RefreshRock(target.Index); // players elsewhere may see the same rock
        }

        _beam.Visible = cutting;
        if (cutting)
        {
            float length = Aimed?.DistanceM ?? range;
            var y = dir.Normalized();
            var x = y.Cross(Mathf.Abs(y.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
            var z = x.Cross(y);
            _beam.GlobalTransform = new Transform3D(new Basis(x, y * length, z), muzzle + y * length * 0.5f);
        }
    }

    World.Universe.SectorStreamer? Sectors => GetTree().GetFirstNodeInGroup(World.Universe.SectorStreamer.GroupName) as World.Universe.SectorStreamer;

    static string MiningSlot(ShipState state) => state.Components.First(c => c.Definition is MiningLaserDefinition).Slot;

    /// <summary>The nearest rock the ray from <paramref name="from"/> along <paramref name="dir"/> meets within range (rocks as spheres).</summary>
    static Target? FindRock(Vector3 from, Vector3 dir, float range, World.Universe.Bubble bubble)
    {
        Target? best = null;
        foreach (var node in ((SceneTree)Engine.GetMainLoop()).GetNodesInGroup(AsteroidField.Group))
        {
            if (node is not AsteroidField { Rocks: { } rocks } field || World.Universe.WorldOrigin.Of(field) != bubble) continue;
            var obstacles = field.LocalObstacles;
            var t = field.GlobalTransform;
            for (int i = 0; i < obstacles.Count; i++)
            {
                float r = obstacles[i].Radius;
                if (r <= 0f || rocks.Rocks[i].Depleted) continue;
                var center = t * ToGodot(obstacles[i].Center);
                var oc = center - from;
                float along = oc.Dot(dir);
                if (along < -r || along - r > range) continue;
                float miss2 = oc.LengthSquared() - along * along;
                if (miss2 > r * r) continue;
                float hit = Mathf.Max(0f, along - Mathf.Sqrt(r * r - miss2));
                if (hit <= range && (best == null || hit < best.Value.DistanceM)) best = new Target(field, i, hit);
            }
        }
        return best;
    }

    static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
