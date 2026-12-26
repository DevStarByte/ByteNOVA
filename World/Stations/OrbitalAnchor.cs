using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Keeps a station in a circular orbit around a star-system body (radius and starting angle from <see cref="OffsetM"/>,
/// period from Kepler), attitude held local-vertical (hangar facing away from the body, -Z toward it), placed in double
/// precision every tick. Far from the player (beyond <see cref="ParkDistanceM"/>) it is hidden and its physics removed.
/// shortcut: orbits in the ecliptic (XZ) plane.
/// </summary>
public partial class OrbitalAnchor : Node3D
{
    public const string Group = "stations";

    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public string Body { get; set; } = "veyra";
    [Export] public Vector3 OffsetM { get; set; }
    [Export] public string DisplayName { get; set; } = "Station";
    /// <summary>Id of this station's market in the economy data.</summary>
    [Export] public string MarketId { get; set; } = "";
    [Export] public float ParkDistanceM { get; set; } = 150_000f;

    /// <summary>Body value for a station held in the belt where the session starts (offset from there; no orbit).</summary>
    public const string Belt = "belt";
    /// <summary>True for a site fixed on the body's surface (a planet landing site): OffsetM is the outward surface
    /// direction and the site does not orbit.</summary>
    [Export] public bool OnSurface { get; set; }
    /// <summary>Height of a surface site's origin above the surface, m.</summary>
    [Export] public float SurfaceAltitudeM { get; set; } = 120f;

    bool InBelt => Body == Belt;

    /// <summary>Outward surface normal at a surface site (the site's local up).</summary>
    public Vector3 SurfaceUp => OffsetM.LengthSquared() > 1e-6f ? OffsetM.Normalized() : Vector3.Right;

    float _boundingRadius = -1f;

    /// <summary>Radius of a sphere round the whole station from its anchor (AI pilots keep out of it), m.</summary>
    public float BoundingRadiusM
    {
        get
        {
            if (_boundingRadius >= 0f) return _boundingRadius;
            var toLocal = GlobalTransform.AffineInverse();
            float r = 0f;
            foreach (var mesh in FindChildren("*", "MeshInstance3D", true, false))
            {
                var m = (MeshInstance3D)mesh;
                var box = m.GetAabb();
                for (int i = 0; i < 8; i++) r = global::System.MathF.Max(r, (toLocal * (m.GlobalTransform * box.GetEndpoint(i))).Length());
            }
            return _boundingRadius = r;
        }
    }

    /// <summary>It moves round a body (a belt station holds still).</summary>
    public bool Orbits => !InBelt;
    public UniversePosition UniversePos => UniversePosAt(System.TimeS);
    public UniversePosition UniversePosAt(double timeS)
    {
        var body = System.System.PositionOf(Body, timeS);
        if (OnSurface)
        {
            var def = System.System.Body(Body);
            if (def == null) return body; // no such body in this system: place at the requested point and skip altitude
            return body + UniversePosition.Scale(new UniversePosition(SurfaceUp.X, SurfaceUp.Y, SurfaceUp.Z), def.RadiusM + SurfaceAltitudeM);
        }
        if (InBelt) return System.System.StartPosition + ToNumerics(OffsetM); // shortcut: belt stations hold still, like the belt's rocks
        // All in doubles: at an orbit's radius a float moves in steps of up to a metre.
        double r = OffsetM.Length(), a = Angle(timeS);
        return new UniversePosition(body.X + r * global::System.Math.Cos(a), body.Y, body.Z + r * global::System.Math.Sin(a));
    }

    /// <summary>Orbital period around the body, s.</summary>
    public double PeriodS
    {
        get
        {
            var def = System.System.Body(Body);
            if (def == null) return 0;
            double a3 = global::System.Math.Pow(OffsetM.Length(), 3);
            double mu = StarSystem.GravitationalConstant * def.MassKg;
            return 2 * global::System.Math.PI * global::System.Math.Sqrt(a3 / mu);
        }
    }

    double Angle(double t) => global::System.Math.Atan2(OffsetM.Z, OffsetM.X) + 2 * global::System.Math.PI * t / PeriodS;

    /// <summary>Position relative to the body at time t, m.</summary>
    public Vector3 RelativePosition(double t)
    {
        double r = OffsetM.Length(), a = Angle(t);
        return new Vector3((float)(r * global::System.Math.Cos(a)), 0f, (float)(r * global::System.Math.Sin(a)));
    }

    /// <summary>Orbital velocity relative to the body, m/s (the world velocity while the local frame rides with the body).</summary>
    public Vector3 RelativeVelocity
    {
        get
        {
            if (OnSurface || InBelt) return Vector3.Zero;
            double r = OffsetM.Length(), a = Angle(System.TimeS), v = 2 * global::System.Math.PI * r / PeriodS;
            return new Vector3((float)(-v * global::System.Math.Sin(a)), 0f, (float)(v * global::System.Math.Cos(a)));
        }
    }

    static global::System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);

    public override void _EnterTree()
    {
        AddToGroup(Group);
        // Placed before the structure below builds its colliders: a kinematic station built at the origin and then moved
        // into place would sweep through whatever sits at the origin (the player's ship at the start).
        TopLevel = true;
        // Synced to physics, a body only follows its own transform, not this anchor's: its hull would stay where it was built.
        foreach (var child in GetChildren()) if (child is AnimatableBody3D hull) hull.SyncToPhysics = false;
        Place();
    }

    /// <summary>Several stations share one scene: the name boards on the hull show this one's name, shrunk to fit if it is longer.</summary>
    public override void _Ready()
    {
        foreach (var node in FindChildren("Name?", nameof(Label3D), true, false))
        {
            var board = (Label3D)node;
            board.PixelSize *= Mathf.Min(1f, (float)board.Text.Length / DisplayName.Length);
            board.Text = DisplayName.ToUpperInvariant();
        }
    }

    public override void _PhysicsProcess(double delta) => Place();

    void Place()
    {
        var local = WorldOrigin.ToWorld(UniversePos, this);
        bool near = local.Length() < ParkDistanceM;
        foreach (var child in GetChildren())
            if (child is Node3D n)
            {
                n.Visible = near;
                n.ProcessMode = near ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
            }
        if (!near) return;
        if (OnSurface)
        {
            // Local up is the outward surface normal, so the pad sits flat on the ground.
            var up = SurfaceUp;
            GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, up)), local);
            return;
        }
        if (InBelt) { GlobalTransform = new Transform3D(Basis.Identity, local); return; }
        var down = -RelativePosition(System.TimeS).Normalized(); // toward the body
        GlobalTransform = new Transform3D(Basis.LookingAt(down, Vector3.Up), local);
    }

    public void Reanchor(UniversePosition at, WorldOrigin origin)
    {
        TopLevel = true;
        foreach (var child in GetChildren()) if (child is AnimatableBody3D hull) hull.SyncToPhysics = false;
        origin.Recenter(at);
        Place();
    }

}
