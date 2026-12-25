using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Factions;
using ByteNOVA.Simulation.Ships;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// Glue between Godot ships and the engine-free combat simulation: collects ship poses each physics tick,
/// spawns projectiles for ships that fire, steps <see cref="ProjectileSystem"/>, routes hits into each ship's
/// <see cref="Simulation.Ships.ShipState"/>, and updates every ship's sensor picture.
/// Ship ids are indices into <see cref="Ships"/> (stable for the session).
/// </summary>
public partial class CombatWorld : Node
{
    public const string ShipGroup = "combat_ships";
    /// <summary>The combat world joins this group so ship-scene nodes (cockpit displays) can find it.</summary>
    public const string WorldGroup = "combat_world";

    readonly ProjectileSystem _projectiles = new();
    readonly MissileSystem _missiles = new(seed: 7);
    readonly List<Detonation> _detonations = new();
    MissileTrack[] _tracks = Array.Empty<MissileTrack>();
    int _decoySide = 1;
    readonly List<ProjectileHit> _hits = new();
    readonly List<NVector3> _obstacleHits = new();
    Obstacle[] _obstacles = Array.Empty<Obstacle>();

    int _visibleFields = -1; // which fields are in play; rocks are rebuilt when it changes (fields stream in and out, TD-084)

    /// <summary>A round struck a rock, at this world point (presentation: dust and sparks).</summary>
    public event Action<Vector3>? ObstacleHit;
    readonly List<ShipController> _ships = new();
    readonly HashSet<ShipController> _firing = new();
    readonly HashSet<TurretState> _turretFiring = new();
    readonly List<ShipEvent> _drained = new();
    HitTarget[] _targets = Array.Empty<HitTarget>();
    SensorTarget[] _sensorTargets = Array.Empty<SensorTarget>();

    public IReadOnlyList<Projectile> Projectiles => _projectiles.Live;
    public IReadOnlyList<Missile> Missiles => _missiles.Live;
    /// <summary>Rocks that stop rounds and missiles (smallest-axis radius).</summary>
    public ReadOnlySpan<Obstacle> Obstacles => _obstacles;
    /// <summary>Rocks as AI pilots must avoid them (largest-axis radius).</summary>
    public ReadOnlySpan<Obstacle> RockBounds => _rockBounds;
    Obstacle[] _rockBounds = Array.Empty<Obstacle>();
    public IReadOnlyList<Decoy> Decoys => _missiles.Decoys;

    /// <summary>A missile went off at this world point; hit = it was on a ship it was homing on (presentation: blast).</summary>
    public event Action<Vector3, bool>? MissileDetonated;
    public IReadOnlyList<ShipController> Ships => _ships;

    /// <summary>Every ship event, once, after each physics tick (presentation subscribes: effects, audio, HUD, shake).</summary>
    public event Action<ShipController, ShipEvent>? ShipEventRaised;

    [Export] public string FactionDataPath { get; set; } = "res://Data/Factions/halden_factions.json";
    /// <summary>Who fights whom, and the player's standing with each faction (saved with the world).</summary>
    public Reputation Reputation { get; private set; } = null!;
    double _time;

    public override void _EnterTree()
    {
        using var file = FileAccess.Open(FactionDataPath, FileAccess.ModeFlags.Read);
        Reputation = new Reputation(FactionData.FromJson(file.GetAsText(), FactionDataPath));
    }

    public override void _Ready()
    {
        AddToGroup(WorldGroup);
        World.Universe.WorldOrigin.Shifted += OnOriginShifted;
        foreach (var node in GetTree().GetNodesInGroup(ShipGroup)) _ships.Add((ShipController)node);
        _targets = new HitTarget[_ships.Count];
        _tracks = new MissileTrack[_ships.Count];
        RebuildRocks();
        _sensorTargets = new SensorTarget[_ships.Count];
    }

    public override void _ExitTree() => World.Universe.WorldOrigin.Shifted -= OnOriginShifted;

    void OnOriginShifted(Vector3 by)
    {
        var n = ToN(by);
        _projectiles.Shift(n);
        _missiles.Shift(n);
        RebuildRocks();
    }

    /// <summary>World-space rock lists from the field's exact local data (no error builds up over shifts); none while parked.</summary>
    /// <summary>Asteroid fields in the scene whose rocks stop rounds (streamed ones come and go).</summary>
    IEnumerable<World.Asteroids.AsteroidField> Fields() =>
        GetTree().GetNodesInGroup(World.Asteroids.AsteroidField.Group).OfType<World.Asteroids.AsteroidField>().Where(f => !f.IsQueuedForDeletion());

    int VisibleFields()
    {
        var key = new HashCode();
        foreach (var f in Fields()) if (f.IsVisibleInTree()) key.Add(f.GetInstanceId());
        return key.ToHashCode();
    }

    void RebuildRocks()
    {
        var live = Fields().Where(f => f.IsVisibleInTree()).ToList(); // parked fields (belt, or a station's) don't count
        _obstacles = live.SelectMany(f => f.LocalObstacles.Select(o => o with { Center = ToN(f.GlobalTransform * ToGodot(o.Center)) })).ToArray();
        _rockBounds = live.SelectMany(f => f.LocalBounds.Select(o => o with { Center = ToN(f.GlobalTransform * ToGodot(o.Center)) })).ToArray();
        _visibleFields = VisibleFields();
    }

    /// <summary>Game time this combat world has run, s (it runs whether or not a ship is parked).</summary>
    public double TimeS => _time;

    public int IdOf(ShipController ship) => _ships.IndexOf(ship);
    public ShipController? ShipById(int id) => id >= 0 && id < _ships.Count ? _ships[id] : null;

    /// <summary>Hold the trigger for this physics tick (call every tick while firing).</summary>
    public void SetFiring(ShipController ship, bool firing)
    {
        if (firing) _firing.Add(ship); else _firing.Remove(ship);
    }

    /// <summary>Hold a turret's trigger for this physics tick (its gunner, TD-086).</summary>
    public void SetTurretFiring(ShipController ship, TurretState turret, bool firing)
    {
        if (firing && ship.State.Turrets.Contains(turret)) _turretFiring.Add(turret); else _turretFiring.Remove(turret);
    }

    public bool AreHostile(ShipController a, int otherId) => ShipById(otherId) is { } b && Reputation.AreHostile(a.Faction, b.Faction);

    /// <summary>The pirates' faction id (bounties are paid for their ships).</summary>
    public const string Pirates = "pirates";

    /// <param name="hostileOnly">AI pilots lock hostiles only; the player may lock anything.</param>
    public bool BeginLock(ShipController ship, bool hostileOnly = false)
    {
        var t = ship.GlobalTransform;
        return ship.State.BeginLock(ToN(t.Origin), ToN(-t.Basis.Z), hostileOnly ? id => AreHostile(ship, id) : null);
    }

    /// <summary>Launches a missile at the ship's locked target, if its rack, lock and range allow (a pilot control).</summary>
    public bool LaunchMissile(ShipController ship)
    {
        if (ship.State.TryLaunchMissile() is not { } rack || ship.State.Sensors.LockedContact is not { } target) return false;
        var t = ship.GlobalTransform;
        var forward = -t.Basis.Z;
        _missiles.Launch(ToN(t * ToGodot(rack.Muzzle)), ToN(ship.LinearVelocity + forward * 40f), ToN(forward), IdOf(ship), target.Id, rack.Definition);
        return true;
    }

    /// <summary>Releases a decoy, alternating sides, drifting aft of the ship (a pilot control).</summary>
    public bool DeployCountermeasure(ShipController ship)
    {
        if (ship.State.TryDeployCountermeasure() is not { } dispenser) return false;
        var t = ship.GlobalTransform;
        _decoySide = -_decoySide;
        var kick = t.Basis * new Vector3(_decoySide * 15f, -10f, 25f);
        _missiles.DeployDecoy(IdOf(ship), ToN(t * ToGodot(dispenser.Mount)), ToN(ship.LinearVelocity + kick),
                              dispenser.Definition.DecoyLifetimeS, dispenser.Definition.Effectiveness);
        return true;
    }

    /// <summary>Missiles homing on this ship (not decoyed): count and nearest range.</summary>
    public (int Count, float NearestM) IncomingMissiles(ShipController ship) => _missiles.Incoming(IdOf(ship), ToN(ship.GlobalPosition));
    /// <summary>Where the nearest missile homing on this ship is, if any.</summary>
    public Vector3? IncomingMissileAt(ShipController ship) => _missiles.NearestIncoming(IdOf(ship), ToN(ship.GlobalPosition)) is { } m ? new Vector3(m.X, m.Y, m.Z) : null;

    readonly Dictionary<ShipController, (double At, int Source)> _lastHit = new();

    /// <summary>How long since this ship was last hit by fire, and where the shooter is now (if it's still in play).</summary>
    public (float SinceS, Vector3? ShooterAt) LastHit(ShipController ship) =>
        _lastHit.TryGetValue(ship, out var h)
            ? ((float)(_time - h.At), ShipById(h.Source) is { Visible: true } s && !s.State.Destroyed ? s.GlobalPosition : null)
            : (float.PositiveInfinity, null);

    readonly List<Obstacle> _hazards = new();

    /// <summary>
    /// What an AI pilot must not fly into, with velocities relative to its flight frame: rocks, the other ships in play
    /// (not cruising), and stations (bounding spheres; <paramref name="except"/> the one a trader is docking at).
    /// </summary>
    public ReadOnlySpan<Obstacle> Hazards(ShipController asker, Vector3 frameVelocity, Node3D? except = null)
    {
        _hazards.Clear();
        var still = ToN(-frameVelocity);
        foreach (var rock in _rockBounds) _hazards.Add(rock with { Velocity = still });
        foreach (var s in _ships)
        {
            if (s == asker || s.State.Destroyed || !s.Visible || !s.CanProcess()) continue;
            var h = s.State.Definition.Hull;
            _hazards.Add(new Obstacle(ToN(s.GlobalPosition), 0.5f * MathF.Sqrt(h.Width * h.Width + h.Height * h.Height + h.Length * h.Length),
                                      ToN(s.LinearVelocity - frameVelocity)));
        }
        foreach (var node in GetTree().GetNodesInGroup(Wreck.Group)) // drifting hulks (TD-081)
            if (node is Wreck w && w.Visible && w.CanProcess())
                _hazards.Add(new Obstacle(ToN(w.GlobalPosition), w.RadiusM, ToN(w.LinearVelocity - frameVelocity)));
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station && station != except && station.GetChildCount() > 0 && station.GetChild<Node3D>(0).Visible)
                _hazards.Add(new Obstacle(ToN(station.GlobalPosition), station.BoundingRadiusM, ToN(station.RelativeVelocity - frameVelocity)));
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_hazards);
    }

    public override void _PhysicsProcess(double delta)
    {
        // A field came into play, was parked or unloaded, or rides on something that moves (a station's orbit): refresh the rocks.
        if (VisibleFields() != _visibleFields || Fields().Any(f => !f.FloatingOrigin && f.IsVisibleInTree())) RebuildRocks();
        float dt = (float)delta;
        _time += delta;
        int count = 0, sensorCount = 0, trackCount = 0;
        for (int id = 0; id < _ships.Count; id++)
        {
            var ship = _ships[id];
            var t = ship.GlobalTransform;
            if (!ship.State.Destroyed && ship.Visible && ship.State.Drive?.State != Simulation.Ships.LongRangeDrive.DriveState.Cruising) // mid-jump: out of combat
            {
                var hull = ship.State.Definition.Hull;
                _targets[count++] = new HitTarget(id, ToN(t.Origin), ToN(t.Basis.GetRotationQuaternion()),
                                                  new NVector3(hull.Width, hull.Height, hull.Length) * 0.5f);
                _sensorTargets[sensorCount++] = new SensorTarget(id, ToN(t.Origin), ToN(ship.LinearVelocity), ship.State.Signature);
                _tracks[trackCount++] = new MissileTrack(id, ToN(t.Origin), ToN(ship.LinearVelocity));
            }
            bool pilot = _firing.Contains(ship);
            if (pilot || ship.State.Turrets.Any(_turretFiring.Contains)) Fire(id, ship, t, pilot);
        }

        _hits.Clear();
        _obstacleHits.Clear();
        _projectiles.Step(dt, _targets.AsSpan(0, count), _hits, _obstacles, _obstacleHits);
        foreach (var p in _obstacleHits) ObstacleHit?.Invoke(new Vector3(p.X, p.Y, p.Z));
        foreach (var hit in _hits) _ships[hit.TargetId].State.ApplyHit(hit.LocalPoint, hit.Damage, hit.OwnerId);

        _detonations.Clear();
        _missiles.Step(dt, _tracks.AsSpan(0, trackCount), _detonations, _obstacles);
        foreach (var d in _detonations)
        {
            var at = new Vector3(d.Position.X, d.Position.Y, d.Position.Z);
            if (d.TargetId >= 0 && d.Damage > 0f)
            {
                var target = _ships[d.TargetId];
                target.State.ApplyHit(ToN(target.GlobalTransform.AffineInverse() * at), d.Damage, d.OwnerId);
            }
            MissileDetonated?.Invoke(at, d.TargetId >= 0);
        }

        for (int id = 0; id < _ships.Count; id++)
        {
            var t = _ships[id].GlobalTransform;
            _ships[id].State.UpdateSensors(id, ToN(t.Origin), ToN(-t.Basis.Z), _sensorTargets.AsSpan(0, sensorCount), dt);
        }

        foreach (var ship in _ships)
        {
            _drained.Clear();
            ship.State.Events.DrainTo(_drained);
            foreach (var e in _drained)
            {
                if (e.Kind is ShipEventKind.ShieldHit or ShipEventKind.HullHit && e.SourceId >= 0) _lastHit[ship] = (_time, e.SourceId);
                if (ShipById(e.SourceId) is { Faction: Reputation.Player } && ship.Faction != Reputation.Player) Judge(ship, e);
                ShipEventRaised?.Invoke(ship, e);
            }
        }
    }

    /// <summary>The player's ship destroyed a ship of this faction (bounty contracts count it).</summary>
    public event Action<string>? PlayerDestroyedShip;

    /// <summary>The player's ship hit or destroyed this one: its faction (and its friends) take note.</summary>
    void Judge(ShipController ship, ShipEvent e)
    {
        if (e.Kind is ShipEventKind.ShieldHit or ShipEventKind.HullHit) Reputation.PlayerAttacked(ship.Faction, IdOf(ship), _time);
        else if (e.Kind == ShipEventKind.Destroyed)
        {
            Reputation.PlayerDestroyed(ship.Faction, IdOf(ship));
            PlayerDestroyedShip?.Invoke(ship.Faction);
        }
    }

    void Fire(int id, ShipController ship, Transform3D t, bool pilot)
    {
        foreach (var weapon in ship.State.Weapons)
        {
            if (!(weapon.Turret == null ? pilot : _turretFiring.Contains(weapon.Turret)) || !ship.State.TryFire(weapon)) continue;
            var muzzle = t * new Vector3(weapon.Muzzle.X, weapon.Muzzle.Y, weapon.Muzzle.Z);
            // Converge on the locked target's range (TD-028), otherwise at the ship's default convergence.
            var local = ship.State.FireDirection(weapon, ship.State.Sensors.LockStatus == LockStatus.Locked ? ship.State.Sensors.LockedContact?.Distance : null);
            var forward = (t.Basis * new Vector3(local.X, local.Y, local.Z)).Normalized();
            _projectiles.Spawn(new Projectile
            {
                Position = ToN(muzzle),
                Velocity = ToN(ship.LinearVelocity + forward * weapon.Definition.MuzzleVelocityMps), // rounds inherit the ship's velocity
                Damage = weapon.Definition.Damage,
                Lifetime = weapon.Definition.ProjectileLifetimeS,
                OwnerId = id,
                Energy = !weapon.Definition.UsesAmmo,
            });
        }
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToGodot(NVector3 v) => new(v.X, v.Y, v.Z);
    static NQuaternion ToN(Quaternion q) => new(q.X, q.Y, q.Z, q.W);
}
