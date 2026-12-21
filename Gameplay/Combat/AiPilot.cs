using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// Puts a <see cref="CombatPilot"/> at the controls of an ordinary ship (the same scene and data the player flies).
/// It only writes what a pilot can: flight command, trigger, lock request. Attacks its locked hostile, else the nearest hostile.
/// With nobody hostile in sensor range it patrols a loop around its home (where it started), or flies its <see cref="Route"/>
/// back and forth; it breaks off chases beyond <see cref="LeashM"/> from home (or from the route). When destroyed, a factory-fresh replacement turns up at home after <see cref="RespawnSeconds"/>.
/// shortcut: no crew body sits in the seat yet; add NPC crew later.
/// </summary>
public partial class AiPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 90f;
    /// <summary>Radius of the patrol loop around the ship's home (where it started), m.</summary>
    [Export] public float PatrolRadiusM { get; set; } = 3000f;
    /// <summary>Beyond this from home the pilot breaks off a chase and heads back.</summary>
    [Export] public float LeashM { get; set; } = 15000f;
    /// <summary>Optional patrol route: points relative to home, m, flown back and forth instead of the loop.</summary>
    [Export] public Vector3[] Route { get; set; } = global::System.Array.Empty<Vector3>();
    const int PatrolPoints = 6;
    PatrolRoute? _route;
    /// <summary>Fly the <see cref="Route"/> (when not diverted); off while posted elsewhere.</summary>
    public bool FollowRoute { get; set; } = true;
    /// <summary>Set by whoever runs a jump: fly toward this world point and leave fights alone (aligning for the drive).</summary>
    public Vector3? SteerTo { get; set; }
    /// <summary>Had a target last tick.</summary>
    public bool Engaged { get; private set; }
    /// <summary>The evasive maneuver being flown, if any.</summary>
    public CombatPilot.Maneuver Maneuver => _pilot.Current;
    /// <summary>Distance from home (or from the route), m: beyond <see cref="LeashM"/> the pilot heads back.</summary>
    public float FromHomeM { get; private set; }
    int _waypoint;

    readonly CombatPilot _pilot = new();
    Simulation.Universe.UniversePosition _spawnAt; // universe position: exact however far the player roams
    Basis _spawnBasis;
    double _deadFor;

    public override void _Ready()
    {
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(Ship.GlobalPosition);
        _spawnBasis = Ship.GlobalBasis;
        Ship.FlightAssist = true;
        if (Route.Length > 0) _route = new PatrolRoute(global::System.Array.ConvertAll(Route, ToN));
        Combat.Reputation.PilotSkill(Ship.Faction).ApplyTo(_pilot); // faction data: aim, reaction, evasion
    }


    public override void _PhysicsProcess(double delta)
    {
        if (Ship.State.Destroyed)
        {
            Combat.SetFiring(Ship, false);
            Ship.Command = default;
            Respawn(delta);
            return;
        }

        var state = Ship.State;
        var sensors = state.Sensors;
        var t = Ship.GlobalTransform;
        // One group at a time (one muzzle velocity, so one lead point): the guns, or the plasma cannon once they're dry.
        state.WeaponGroup = global::System.Linq.Enumerable.Any(state.Weapons, w => w.Group == 1 && w.Ammo > 0) ? 1 : 2;
        _pilot.FuelFraction = state.Propellant / state.Definition.PropellantCapacityKg;
        float muzzleSpeed = state.AimMuzzleVelocity ?? 1000f;
        var q = t.Basis.GetRotationQuaternion();
        var home = World.Universe.WorldOrigin.ToWorld(_spawnAt);
        bool onRoute = _route != null && FollowRoute && _realHome == null; // a diverted pilot hunts around the mayday instead
        FromHomeM = onRoute ? _route!.DistanceFrom(ToN(t.Origin - home)) : t.Origin.DistanceTo(home);
        bool leashed = FromHomeM > LeashM;
        var waypoint = SteerTo ?? (onRoute ? home + ToG(_route!.Next(ToN(t.Origin - home))) : NextWaypoint(home, t.Origin));
        var target = leashed || SteerTo != null ? null : CombatPilot.PickTarget(sensors.Contacts, sensors.LockedContact, id => Combat.AreHostile(Ship, id));
        Engaged = target != null;
        if (leashed && sensors.LockStatus != Simulation.Combat.LockStatus.None) sensors.ClearLock();
        var limits = state.Limits;
        _pilot.StopAccelMps2 = global::System.MathF.Min(limits.Reverse, global::System.MathF.Min(limits.Lateral, limits.Vertical)) / state.Mass;
        var (sinceHit, shooter) = Combat.LastHit(Ship);
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity - Ship.ReferenceVelocity),
                                     target, sensors.LockStatus, muzzleSpeed, (float)delta,
                                     Combat.IncomingMissiles(Ship).NearestM, Combat.Hazards(Ship, Ship.ReferenceVelocity), ToN(waypoint),
                                     sinceHit, shooter is { } s ? ToN(s) : null, Combat.IncomingMissileAt(Ship) is { } m ? ToN(m) : null);
        Ship.Command = decision.Command;
        Combat.SetFiring(Ship, decision.Fire);
        if (decision.RequestLock) Combat.BeginLock(Ship, hostileOnly: true);
        if (decision.LaunchMissile) Combat.LaunchMissile(Ship);
        if (decision.DeployCountermeasure) Combat.DeployCountermeasure(Ship);
    }

    /// <summary>Makes the ship's current position its home (patrol centre, leash anchor, where replacements turn up).</summary>
    public void MakeHomeHere() => SetHome(Ship.GlobalPosition);

    Simulation.Universe.UniversePosition? _realHome; // set while diverted to a raid

    /// <summary>In play: not destroyed, not parked, not mid-jump.</summary>
    public bool Alive => !Ship.State.Destroyed && Ship.Visible && Ship.CanProcess();
    public bool Diverted => _realHome != null;

    /// <summary>Send this pilot to hunt around a point (a raid): its patrol and leash centre on it until it returns home.</summary>
    public void Divert(Vector3 worldPoint)
    {
        _realHome ??= _spawnAt;
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(worldPoint);
    }

    public void ReturnHome()
    {
        if (_realHome is { } home) _spawnAt = home;
        _realHome = null;
    }

    /// <summary>Moves home (patrol centre, leash anchor, where replacements turn up) to a universe position.</summary>
    public void SetHomeAt(Simulation.Universe.UniversePosition at) => _spawnAt = at;

    public void SetHome(Vector3 worldPosition)
    {
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(worldPosition);
        _spawnBasis = Ship.GlobalBasis;
    }

    /// <summary>Patrol loop: points on a circle around home; move on when within 300 m of the current one.</summary>
    Vector3 NextWaypoint(Vector3 home, Vector3 at)
    {
        float angle = Mathf.Tau * _waypoint / PatrolPoints;
        var point = home + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * PatrolRadiusM;
        if (at.DistanceTo(point) < 300f) _waypoint = (_waypoint + 1) % PatrolPoints;
        return point;
    }

    void Respawn(double delta)
    {
        if (Ship.Visible)
        {
            Ship.Visible = false;
            _deadFor = 0;
        }
        _deadFor += delta;
        if (_deadFor < RespawnSeconds) return;

        ReturnHome(); // replacements turn up at the real home, not at a raid
        Ship.ResetToFactory(new Transform3D(_spawnBasis, World.Universe.WorldOrigin.ToWorld(_spawnAt)));
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToG(NVector3 v) => new(v.X, v.Y, v.Z);
}
