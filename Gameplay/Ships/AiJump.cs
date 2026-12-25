using System;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// An AI ship's long-range jump, made as the player makes one (TD-071): Nav mode, the drive pre-spools while the pilot
/// turns onto the stop point, then it engages. A cruising ship is out of combat (CombatWorld skips it) and out of local
/// physics: its universe position is tracked in double precision and it is drawn only while within view. At the stop
/// point it drops out in Flight mode, in play if near the player, else parked there with the world origin (TD-045).
/// Step it from a node that isn't a child of the ship: the ship is disabled while it cruises.
/// </summary>
public sealed class AiJump
{
    /// <summary>Nose within this of the stop point before the drive engages, rad.</summary>
    const float AlignRad = 0.17f;

    readonly ShipController _ship;
    readonly WorldOrigin _origin;
    readonly Func<UniversePosition> _aim;
    readonly Func<Vector3> _arrivalVelocity;
    readonly bool _vanish;
    DriveTransit? _transit;

    public bool Done { get; private set; }
    public bool Cruising => _transit != null && !Done;
    /// <summary>Where the ship is (tracked while cruising).</summary>
    public UniversePosition At => _transit?.At ?? WorldOrigin.ToUniverse(_ship);

    AiJump(ShipController ship, WorldOrigin origin, Func<UniversePosition> aim, Func<Vector3> arrivalVelocity, bool vanish)
    {
        (_ship, _origin, _aim, _arrivalVelocity, _vanish) = (ship, origin, aim, arrivalVelocity, vanish);
    }

    /// <summary>Jump from where the ship is. <paramref name="vanish"/>: finished once out of view (the trip itself stays abstract).</summary>
    public static AiJump Depart(ShipController ship, WorldOrigin origin, Func<UniversePosition> aim, Func<Vector3> arrivalVelocity, bool vanish = false)
    {
        ship.State.SetMode(ShipMode.Nav);
        return new AiJump(ship, origin, aim, arrivalVelocity, vanish);
    }

    /// <summary>A jump from elsewhere arriving: the ship is already under way at <paramref name="from"/> (spooled at its origin).</summary>
    public static AiJump Arrive(ShipController ship, WorldOrigin origin, UniversePosition from, Func<UniversePosition> aim, Func<Vector3> arrivalVelocity)
    {
        var jump = new AiJump(ship, origin, aim, arrivalVelocity, false);
        ship.State.SetMode(ShipMode.Nav);
        ship.State.Drive?.Precharge(float.MaxValue);
        origin.Release(ship);
        if (ship.State.EngageDrive(from.DistanceTo(aim()))) jump.Leave(from);
        else jump.Drop(aim()); // no working drive or too short a hop: it's simply there
        return jump;
    }

    /// <summary>Call every physics tick. Returns where to steer while aligning (null otherwise).</summary>
    public Vector3? Step(float dt)
    {
        if (Done) return null;
        if (_ship.State.Destroyed || _ship.State.Drive is not { } drive) { Abort(); return null; }
        if (_transit == null)
        {
            var here = WorldOrigin.ToUniverse(_ship);
            var aim = _aim();
            var dir = aim - here;
            var toward = new Vector3(dir.X, dir.Y, dir.Z).Normalized();
            if (drive.Charged && (-_ship.GlobalBasis.Z).AngleTo(toward) < AlignRad && _ship.State.EngageDrive(here.DistanceTo(aim))) Leave(here);
            return _ship.GlobalPosition + toward * 10_000f;
        }
        _transit.Step(drive, dt, _aim());
        bool inView = Show(_transit.At);
        if (drive.State == LongRangeDrive.DriveState.Idle) Drop(_transit.At);
        else if (_vanish && !inView) Abort();
        return null;
    }

    /// <summary>Ends the jump where the ship is now: drive off, Flight mode, back with the world origin.</summary>
    public void Abort()
    {
        if (Done) return;
        Done = true;
        _ship.State.Drive?.Disengage();
        _ship.State.SetMode(ShipMode.Flight);
        _ship.AddToGroup(WorldOrigin.Group);
    }

    void Leave(UniversePosition from)
    {
        _transit = new DriveTransit(from);
        _ship.RemoveFromGroup(WorldOrigin.Group); // the jump places it; floating-origin shifts must not
        _ship.Command = default;
        _ship.LinearVelocity = Vector3.Zero;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ProcessMode = Node.ProcessModeEnum.Disabled; // out of local physics while the drive carries it
        Show(from);
    }

    /// <summary>Draws the cruising ship where it is, if any player is near enough to see it.</summary>
    bool Show(UniversePosition at)
    {
        var bubble = WorldOrigin.Near(at, _origin.ParkDistanceM);
        _ship.Visible = bubble != null;
        if (bubble == null) return false;
        Bubbles.Enter(_ship, bubble);
        _ship.GlobalPosition = WorldOrigin.ToWorld(at, bubble);
        return true;
    }

    void Drop(UniversePosition at)
    {
        Abort();
        if (_origin.Place(_ship, at)) _ship.LinearVelocity = _arrivalVelocity(); // matched to the destination, as the drive delivers it
    }
}
