using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Holds a station at a fixed offset from a star-system body (station-keeping), placed in double precision every tick.
/// Far from the player (beyond <see cref="ParkDistanceM"/>) the station is hidden and its physics removed.
/// shortcut: fixed offset in the body's frame (no orbit around the body), fine while nothing else orbits there.
/// </summary>
public partial class OrbitalAnchor : Node3D
{
    public const string Group = "stations";

    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public string Body { get; set; } = "veyra";
    [Export] public Vector3 OffsetM { get; set; }
    [Export] public string DisplayName { get; set; } = "Station";
    [Export] public float ParkDistanceM { get; set; } = 150_000f;

    public UniversePosition UniversePos => System.System.PositionOf(Body, System.TimeS) + new System.Numerics.Vector3(OffsetM.X, OffsetM.Y, OffsetM.Z);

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
        if (near) GlobalPosition = local;
    }
}
