using ByteNOVA.Gameplay.Player;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// A landing pad with docking clamps. Place the node at the docked ship's pose. A ship inside <see cref="RangeM"/>,
/// slower than <see cref="MaxSpeedMps"/> relative to the station, can dock: it is clamped (frozen) onto the pad until
/// released. While docked its hatch leads onto the station deck at <see cref="DeckStand"/>.
/// </summary>
public partial class DockingPort : Node3D
{
    public const string Group = "docking_ports";

    [Export] public ShipInterior StationGrid { get; set; } = null!;
    /// <summary>Grid-local point on the deck where crew step off a docked ship.</summary>
    [Export] public Vector3 DeckStand { get; set; }
    [Export] public float RangeM { get; set; } = 40f;
    [Export] public float MaxSpeedMps { get; set; } = 3f;

    public ShipController? Docked { get; private set; }

    /// <summary>The station this port belongs to, if it orbits as one.</summary>
    public World.Stations.OrbitalAnchor? Station
    {
        get
        {
            for (var n = GetParent(); n != null; n = n.GetParent())
                if (n is World.Stations.OrbitalAnchor anchor) return anchor;
            return null;
        }
    }

    /// <summary>The station's velocity in the local frame (its orbital motion), m/s.</summary>
    public Vector3 StationVelocity => Station?.RelativeVelocity ?? Vector3.Zero;

    /// <summary>A ship's speed relative to the station.</summary>
    public float RelativeSpeed(ShipController ship) => (ship.LinearVelocity - StationVelocity).Length();

    public override void _EnterTree() => AddToGroup(Group);

    public bool InRange(ShipController ship) => IsVisibleInTree() && World.Universe.WorldOrigin.Together(this, ship) && ship.GlobalPosition.DistanceTo(GlobalPosition) < RangeM;

    /// <summary>Clamp the ship onto the pad, or release it. False if it can't dock (too far, too fast, pad taken).</summary>
    public bool Toggle(ShipController ship)
    {
        if (Docked == ship)
        {
            Docked = null;
            ship.DockedAt = null;
            ship.Freeze = false;
            ship.LinearVelocity = StationVelocity; // released co-orbiting with the station
            ship.AngularVelocity = Vector3.Zero;
            return true;
        }
        if (Docked != null || !InRange(ship) || RelativeSpeed(ship) > MaxSpeedMps) return false;
        Docked = ship;
        ship.DockedAt = this;
        ship.Freeze = true;
        Hold();
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Docked != null) Hold();
    }

    void Hold()
    {
        Docked!.GlobalTransform = GlobalTransform;
        Docked.LinearVelocity = StationVelocity;
        Docked.AngularVelocity = Vector3.Zero;
        Docked.ResetPhysicsInterpolation();
    }

    /// <summary>Off a docked ship onto the deck.</summary>
    public void Disembark(PlayerCharacter player)
    {
        var padLocal = StationGrid.Host.GlobalTransform.AffineInverse() * GlobalPosition;
        player.MoveToGrid(StationGrid, DeckStand, padLocal - DeckStand); // facing the ship
    }
}
