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
/// Low on propellant or gun ammunition it breaks off, flies to its base (the nearest station of a faction not hostile to
/// it within <see cref="BaseRangeM"/>, else its home: a pirate den) and is refitted there over <see cref="ResupplySeconds"/> (TD-078).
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
    [Export] public float ResupplySeconds { get; set; } = 600f;
    [Export] public float BaseRangeM { get; set; } = 60_000f;
    /// <summary>Below these the pilot goes home to resupply (above the 25 % propellant reserve it fights on).</summary>
    public const float LowFuelFraction = 0.3f, LowAmmoFraction = 0.1f;

    public enum Supply { OnDuty, Returning, Docked }
    public Supply SupplyState { get; private set; }
    /// <summary>The station it resupplies at, or null for its home (a den).</summary>
    public World.Stations.OrbitalAnchor? Base { get; private set; }
    double _readyAt;
    bool _onApproach; // lined up on the base's hangar axis: in to the mouth from here
    static readonly Vector3 ApproachLocal = new(0f, 6f, 1500f);
    /// <summary>Where a refitted ship is out of the hangar, clear of the structure (placed inside it, physics throws it out).</summary>
    static readonly Vector3 ExitLocal = new(0f, 6f, 300f);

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
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(Ship);
        _spawnBasis = Ship.GlobalBasis;
        Ship.FlightAssist = true;
        if (Route.Length > 0) _route = new PatrolRoute(global::System.Array.ConvertAll(Route, ToN));
        Combat.Reputation.PilotSkill(Ship.Faction).ApplyTo(_pilot); // faction data: aim, reaction, evasion
        _loot = new global::System.Random(Name.ToString().GetHashCode() ^ Ship.Name.ToString().Length); // per pilot, same each run
        if (!Managed) Callable.From(StockLoot).CallDeferred(); // children are ready before their ship and the economy
    }

    /// <summary>
    /// Flies a faction's warship agent (TD-091): no respawn from thin air (a loss is the faction's), and idle while no agent
    /// is bound (the ship is a pooled hull, hidden and frozen).
    /// </summary>
    [Export] public bool Managed { get; set; }
    /// <summary>An agent is flying this ship now.</summary>
    public bool Bound { get; private set; }

    /// <summary>Takes over an agent's ship state at its place and speed (promotion).</summary>
    public void Bind(Simulation.Ships.ShipState state, Vector3 at, Vector3 velocity, Vector3 facing)
    {
        Ship.ProcessMode = ProcessModeEnum.Inherit; // back into physics first: state set while removed doesn't survive
        Ship.Freeze = false;
        if (facing.LengthSquared() < 1e-6f) facing = Vector3.Forward;
        var up = Mathf.Abs(facing.Normalized().Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        Ship.ResetToFactory(new Transform3D(Basis.LookingAt(facing, up), at));
        Ship.ReplaceState(state); // the agent's very state: hull, cargo, ammunition, propellant
        Ship.LinearVelocity = velocity;
        Ship.FlightAssist = true;
        Ship.Visible = true;
        SupplyState = Supply.OnDuty;
        Base = null;
        _onApproach = false;
        _realHome = null;
        _spawnBasis = Ship.GlobalBasis;
        Bound = true;
    }

    /// <summary>Back to the pool (demotion or loss): hidden, frozen, out of the fight.</summary>
    public void Unbind()
    {
        Bound = false;
        Combat.SetFiring(Ship, false);
        Ship.Command = default;
        if (Ship.State.Sensors.LockStatus != Simulation.Combat.LockStatus.None) Ship.State.Sensors.ClearLock();
        Ship.Visible = false;
        Ship.ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Patrol route relative to home (empty: loop round home), as the faction's orders say.</summary>
    public void SetRoute(Vector3[] relative)
    {
        Route = relative;
        _route = relative.Length > 0 ? new PatrolRoute(global::System.Array.ConvertAll(relative, ToN)) : null;
    }

    global::System.Random _loot = null!;
    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    /// <summary>A pirate sets out with the den's stolen goods and a little of its own (TD-081).</summary>
    void StockLoot()
    {
        if (Ship.Faction == CombatWorld.Pirates && Economy is { } economy)
            Simulation.Economy.Salvage.StockPirate(Ship.State.Cargo, economy.PirateStash, economy.Data, _loot);
    }


    public override void _PhysicsProcess(double delta)
    {
        if (Managed && !Bound) return;
        if (Managed && Ship.State.Destroyed) // the director hears of it and unbinds; no replacement from thin air
        {
            Combat.SetFiring(Ship, false);
            Ship.Command = default;
            return;
        }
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
        if (SupplyState == Supply.Docked)
        {
            Combat.SetFiring(Ship, false);
            Ship.Command = default;
            if (Combat.TimeS >= _readyAt) Undock();
            return;
        }
        if (SupplyState == Supply.OnDuty && Low(state)) ResupplyNow();
        Vector3? dockPoint = SupplyState == Supply.Returning ? DockPoint() : null;
        if (dockPoint is { } dp && t.Origin.DistanceTo(dp) < 300f)
        {
            if (Base == null || _onApproach) { Dock(); return; }
            _onApproach = true; // on the axis: now in to the mouth
            dockPoint = DockPoint();
        }
        // One group at a time (one muzzle velocity, so one lead point): the guns, or the plasma cannon once they're dry.
        state.WeaponGroup = global::System.Linq.Enumerable.Any(state.Weapons, w => w.Group == 1 && w.Ammo > 0) ? 1 : 2;
        _pilot.FuelFraction = state.Propellant / state.Definition.PropellantCapacityKg;
        float muzzleSpeed = state.AimMuzzleVelocity ?? 1000f;
        var q = t.Basis.GetRotationQuaternion();
        var home = World.Universe.WorldOrigin.ToWorld(_spawnAt, Ship);
        bool onRoute = _route != null && FollowRoute && _realHome == null; // a diverted pilot hunts around the mayday instead
        FromHomeM = onRoute ? _route!.DistanceFrom(ToN(t.Origin - home)) : t.Origin.DistanceTo(home);
        bool leashed = FromHomeM > LeashM;
        var waypoint = SteerTo ?? dockPoint ?? (onRoute ? home + ToG(_route!.Next(ToN(t.Origin - home))) : NextWaypoint(home, t.Origin));
        var target = leashed || SteerTo != null || dockPoint != null ? null : CombatPilot.PickTarget(sensors.Contacts, sensors.LockedContact, id => Combat.AreHostile(Ship, id));
        Engaged = target != null;
        if (leashed && sensors.LockStatus != Simulation.Combat.LockStatus.None) sensors.ClearLock();
        var limits = state.Limits;
        _pilot.StopAccelMps2 = global::System.MathF.Min(limits.Reverse, global::System.MathF.Min(limits.Lateral, limits.Vertical)) / state.Mass;
        var (sinceHit, shooter) = Combat.LastHit(Ship);
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity - Ship.ReferenceVelocity),
                                     target, sensors.LockStatus, muzzleSpeed, (float)delta,
                                     Combat.IncomingMissiles(Ship).NearestM, Combat.Hazards(Ship, Ship.ReferenceVelocity, except: _onApproach ? Base : null), ToN(waypoint),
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
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(worldPoint, World.Universe.WorldOrigin.Of(Ship));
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
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(worldPosition, World.Universe.WorldOrigin.Of(Ship));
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

    static bool Low(Simulation.Ships.ShipState state)
    {
        if (state.Propellant < LowFuelFraction * state.Definition.PropellantCapacityKg) return true;
        int capacity = 0, rounds = 0;
        foreach (var w in state.Weapons)
            if (w.Definition.UsesAmmo) { capacity += w.Definition.AmmoCapacity; rounds += w.Ammo; }
        return capacity > 0 && rounds < LowAmmoFraction * capacity;
    }

    /// <summary>Break off and go to the base for a refit (also used by tests).</summary>
    public void ResupplyNow()
    {
        if (SupplyState != Supply.OnDuty) return;
        SupplyState = Supply.Returning;
        Base = null;
        _onApproach = false;
        float best = BaseRangeM;
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station && World.Universe.WorldOrigin.Together(station, Ship) && station.GetChildCount() > 0 && station.GetChild<Node3D>(0).Visible
                && Combat.Reputation.MarketOwner(station.MarketId) is { } owner && !Combat.Reputation.AreHostile(Ship.Faction, owner.Id)
                && station.GlobalPosition.DistanceTo(Ship.GlobalPosition) is var d && d < best)
                (Base, best) = (station, d);
        if (Ship.State.Sensors.LockStatus != Simulation.Combat.LockStatus.None) Ship.State.Sensors.ClearLock();
    }

    /// <summary>A station base: 1.5 km out on its hangar axis, then the hangar mouth (as traders fly in). A den: home.</summary>
    Vector3 DockPoint() => Base != null ? Base.GlobalTransform * (_onApproach ? Gameplay.Ships.TrafficPilot.MouthLocal : ApproachLocal)
                                        : World.Universe.WorldOrigin.ToWorld(_realHome ?? _spawnAt, Ship);

    /// <summary>Inside (a hangar, or a den's hidden berth): out of sight and out of the fight while the refit runs.</summary>
    void Dock()
    {
        SupplyState = Supply.Docked;
        _readyAt = Combat.TimeS + ResupplySeconds;
        Combat.SetFiring(Ship, false);
        Ship.Command = default;
        // Berthed: at rest with its base, so flight assist has nothing to correct (it would burn propellant in the hangar).
        Ship.LinearVelocity = Base?.RelativeVelocity ?? Vector3.Zero;
        Ship.AngularVelocity = Vector3.Zero;
        Ship.Visible = false;
        Ship.Freeze = true;
    }

    void Undock()
    {
        Simulation.Economy.ShipService.Refit(Ship.State);
        SupplyState = Supply.OnDuty;
        if (Base is { } station) // just out of the hangar on its axis, matched to the station
        {
            var outward = station.GlobalBasis * Vector3.Back;
            Ship.GlobalTransform = new Transform3D(Basis.LookingAt(outward, station.GlobalBasis.Y), station.GlobalTransform * ExitLocal);
            Ship.LinearVelocity = station.RelativeVelocity;
        }
        Ship.Freeze = false;
        Ship.Visible = true;
        Ship.ResetPhysicsInterpolation();
        Base = null;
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
        SupplyState = Supply.OnDuty; // a factory-fresh replacement
        Base = null;
        Ship.ResetToFactory(new Transform3D(_spawnBasis, World.Universe.WorldOrigin.ToWorld(_spawnAt, Ship)));
        StockLoot();
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToG(NVector3 v) => new(v.X, v.Y, v.Z);
}
