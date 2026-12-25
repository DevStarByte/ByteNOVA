using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// One patrol ship's duty rotation (TD-071): it starts on its belt route, and route and a post off a station alternate
/// every <see cref="DutyS"/> of game time. In play, the ship jumps with its long-range drive like the player (<see cref="AiJump"/>); it never
/// leaves a fight or a mayday to do so. Parked far from the player it stays abstract: a change of duty moves it to the
/// other post at once, and at the station post it rides along with the station's orbit. A duty change that brings it
/// to where the player is becomes a real drop-in.
/// </summary>
public partial class PatrolRotation : Node
{
    [Export] public AiPilot Pilot { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public World.Stations.OrbitalAnchor Station { get; set; } = null!;
    /// <summary>The station post, station-local: out along the hangar axis, clear of the traffic's jump point.</summary>
    [Export] public Vector3 PostLocal { get; set; } = new(0f, 6f, 6000f);
    [Export] public double DutyS { get; set; } = 1200;
    /// <summary>A drop-in toward the player starts this far out (at least the drive's shortest hop), m.</summary>
    [Export] public double DropInFromM { get; set; } = 60_000;

    UniversePosition _beltHome;
    bool _atStation;
    AiJump? _jump;
    bool _wantStation;
    double _changeAtS;

    public bool AtStation => _atStation;
    public AiJump? Jump => _jump;
    bool WantStation => _wantStation;

    /// <summary>The station post right now (the station orbits).</summary>
    public UniversePosition Post
    {
        get
        {
            var offset = Station.GlobalBasis * PostLocal;
            return Station.UniversePos + new System.Numerics.Vector3(offset.X, offset.Y, offset.Z);
        }
    }

    UniversePosition DutyPoint(bool station) => station ? Post : _beltHome;
    Vector3 DutyVelocity(bool station) => station ? Station.RelativeVelocity : Vector3.Zero;

    public override void _Ready()
    {
        _beltHome = WorldOrigin.ToUniverse(Pilot.Ship.GlobalPosition);
        _changeAtS = System.TimeS + DutyS;
    }

    /// <summary>Change duty now (as if the shift had ended), if the ship is free to go. True if the jump started.</summary>
    public bool RotateNow()
    {
        if (!StartJump(!_atStation)) return false;
        _wantStation = _atStation;
        _changeAtS = System.TimeS + DutyS;
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Pilot.Managed && !Pilot.Bound) { _jump?.Abort(); _jump = null; return; } // an agent out of sight: the faction model has it (TD-091)
        var ship = Pilot.Ship;
        if (System.TimeS >= _changeAtS) // the shift is over
        {
            _wantStation = !_wantStation;
            _changeAtS = System.TimeS + DutyS;
        }
        if (_jump != null)
        {
            Pilot.SteerTo = _jump.Step((float)delta);
            if (!_jump.Done) return;
            _jump = null;
            Pilot.SteerTo = null;
            if (!ship.State.Destroyed) Arrived();
            return;
        }
        if (Origin.IsParked(ship))
        {
            if (WantStation != _atStation) Abstract(WantStation);
            else if (_atStation) Origin.Place(ship, Post); // ride along with the orbit; in play once the player is near
            return;
        }
        if (_atStation && !Pilot.Diverted) Pilot.SetHomeAt(Post); // a mayday's divert owns home until it ends
        if (WantStation != _atStation) StartJump(WantStation);
    }

    bool StartJump(bool toStation)
    {
        if (_jump != null || !Pilot.Alive || Pilot.Engaged || Pilot.Diverted) return false;
        _atStation = toStation;
        _jump = AiJump.Depart(Pilot.Ship, Origin, () => DutyPoint(toStation), () => DutyVelocity(toStation));
        return true;
    }

    /// <summary>A duty change while parked: jump off-screen at once, or drop in where the player can see it.</summary>
    void Abstract(bool toStation)
    {
        _atStation = toStation;
        var to = DutyPoint(toStation);
        if (WorldOrigin.ToWorld(to).Length() > Origin.ParkDistanceM * 0.9f)
        {
            Origin.Place(Pilot.Ship, to);
            Arrived();
            return;
        }
        var from = DutyPoint(!toStation);
        var back = from - to; // drop in along the line from the other post
        var start = to + UniversePosition.Scale(new UniversePosition(back.X, back.Y, back.Z), DropInFromM / back.Length());
        _jump = AiJump.Arrive(Pilot.Ship, Origin, start, () => DutyPoint(toStation), () => DutyVelocity(toStation));
    }

    void Arrived()
    {
        Pilot.FollowRoute = !_atStation;
        Pilot.SetHomeAt(DutyPoint(_atStation));
    }
}
