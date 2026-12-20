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

    public UniversePosition UniversePos => System.System.PositionOf(Body, System.TimeS) + ToNumerics(RelativePosition(System.TimeS));

    /// <summary>Orbital period around the body, s.</summary>
    public double PeriodS => 2 * global::System.Math.PI * global::System.Math.Sqrt(global::System.Math.Pow(OffsetM.Length(), 3)
                             / (StarSystem.GravitationalConstant * System.System.Body(Body).MassKg));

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
            double r = OffsetM.Length(), a = Angle(System.TimeS), v = 2 * global::System.Math.PI * r / PeriodS;
            return new Vector3((float)(-v * global::System.Math.Sin(a)), 0f, (float)(v * global::System.Math.Cos(a)));
        }
    }

    static global::System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        TopLevel = true;
        Place();
    }

    public override void _PhysicsProcess(double delta) => Place();

    void Place()
    {
        var local = WorldOrigin.ToWorld(UniversePos);
        bool near = local.Length() < ParkDistanceM;
        foreach (var child in GetChildren())
            if (child is Node3D n)
            {
                n.Visible = near;
                n.ProcessMode = near ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
            }
        if (!near) return;
        var down = -RelativePosition(System.TimeS).Normalized(); // toward the body
        GlobalTransform = new Transform3D(Basis.LookingAt(down, Vector3.Up), local);
    }
}
