using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Factions;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.World.Universe;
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

    /// <summary>What flies and what stops it in one bubble (TD-092): positions in different bubbles don't compare.</summary>
    sealed class Arena
    {
        public readonly ProjectileSystem Projectiles = new();
        public readonly MissileSystem Missiles = new(seed: 7);
        public Obstacle[] Obstacles = Array.Empty<Obstacle>();
        public Obstacle[] RockBounds = Array.Empty<Obstacle>();
        public int VisibleFields = -1; // which fields are in play; rocks are rebuilt when it changes (fields stream in and out, TD-084)
    }
    readonly Dictionary<Bubble, Arena> _arenas = new();
    Arena In(Bubble b) => _arenas.TryGetValue(b, out var a) ? a : _arenas[b] = new Arena();
    Arena Of(Node node) => In(WorldOrigin.Of(node));
    Arena Main => In(WorldOrigin.Main);
    readonly List<Detonation> _detonations = new();
    MissileTrack[] _tracks = Array.Empty<MissileTrack>();
    int _decoySide = 1;
    readonly List<ProjectileHit> _hits = new();
    readonly List<NVector3> _obstacleHits = new();

    /// <summary>A round struck a rock, at this world point (presentation: dust and sparks).</summary>
    public event Action<Vector3>? ObstacleHit;
    /// <summary>The same for every bubble (the co-op host tells its clients): where, and a missile that hit, one that missed, or (null) a round on a rock.</summary>
    public event Action<Bubble, Vector3, bool?>? Burst;
    readonly List<ShipController> _ships = new();
    readonly HashSet<ShipController> _firing = new();
    readonly HashSet<TurretState> _turretFiring = new();
    readonly List<ShipEvent> _drained = new();
    HitTarget[] _targets = Array.Empty<HitTarget>();
    SensorTarget[] _sensorTargets = Array.Empty<SensorTarget>();

    public IReadOnlyList<Projectile> Projectiles => Main.Projectiles.Live;
    public IReadOnlyList<Missile> Missiles => Main.Missiles.Live;
    /// <summary>Rocks that stop rounds and missiles (smallest-axis radius).</summary>
    public ReadOnlySpan<Obstacle> Obstacles => Main.Obstacles;
    /// <summary>Rocks as AI pilots must avoid them (largest-axis radius).</summary>
    public ReadOnlySpan<Obstacle> RockBounds => Main.RockBounds;
    public IReadOnlyList<Decoy> Decoys => Main.Missiles.Decoys;
    /// <summary>Rounds, missiles and decoys in the space round a node.</summary>
    public (IReadOnlyList<Projectile> Rounds, IReadOnlyList<Missile> Missiles, IReadOnlyList<Decoy> Decoys) Around(Node node) =>
        (Of(node).Projectiles.Live, Of(node).Missiles.Live, Of(node).Missiles.Decoys);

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
        WorldOrigin.Shifted += OnOriginShifted;
        foreach (var node in GetTree().GetNodesInGroup(ShipGroup)) Register((ShipController)node);
        RebuildRocks(WorldOrigin.Main);
    }

    /// <summary>A ship that joined after the start (a co-op player's own): it gets the next id. Ships are never unregistered: ids stay stable.</summary>
    public void Register(ShipController ship)
    {
        if (_ships.Contains(ship)) return;
        _ships.Add(ship);
        _targets = new HitTarget[_ships.Count];
        _tracks = new MissileTrack[_ships.Count];
        _sensorTargets = new SensorTarget[_ships.Count];
    }

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    void OnOriginShifted(Bubble bubble, Vector3 by)
    {
        In(bubble).Projectiles.Shift(ToN(by));
        In(bubble).Missiles.Shift(ToN(by));
        RebuildRocks(bubble);
    }

    /// <summary>Asteroid fields in this bubble whose rocks stop rounds (streamed ones come and go).</summary>
    IEnumerable<World.Asteroids.AsteroidField> Fields(Bubble bubble) =>
        GetTree().GetNodesInGroup(World.Asteroids.AsteroidField.Group).OfType<World.Asteroids.AsteroidField>().Where(f => !f.IsQueuedForDeletion() && WorldOrigin.Of(f) == bubble);

    int VisibleFields(Bubble bubble)
    {
        var key = new HashCode();
        foreach (var f in Fields(bubble)) if (f.IsVisibleInTree()) key.Add(f.GetInstanceId());
        return key.ToHashCode();
    }

    /// <summary>World-space rock lists from the field's exact local data (no error builds up over shifts); none while parked.</summary>
    void RebuildRocks(Bubble bubble)
    {
        var live = Fields(bubble).Where(f => f.IsVisibleInTree()).ToList(); // parked fields (belt, or a station's) don't count
        var arena = In(bubble);
        arena.Obstacles = live.SelectMany(f => f.LocalObstacles.Select(o => o with { Center = ToN(f.GlobalTransform * ToGodot(o.Center)) })).ToArray();
        arena.RockBounds = live.SelectMany(f => f.LocalBounds.Select(o => o with { Center = ToN(f.GlobalTransform * ToGodot(o.Center)) })).ToArray();
        arena.VisibleFields = VisibleFields(bubble);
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
        Of(ship).Missiles.Launch(ToN(t * ToGodot(rack.Muzzle)), ToN(ship.LinearVelocity + forward * 40f), ToN(forward), IdOf(ship), target.Id, rack.Definition);
        return true;
    }

    /// <summary>Releases a decoy, alternating sides, drifting aft of the ship (a pilot control).</summary>
    public bool DeployCountermeasure(ShipController ship)
    {
        if (ship.State.TryDeployCountermeasure() is not { } dispenser) return false;
        var t = ship.GlobalTransform;
        _decoySide = -_decoySide;
        var kick = t.Basis * new Vector3(_decoySide * 15f, -10f, 25f);
        Of(ship).Missiles.DeployDecoy(IdOf(ship), ToN(t * ToGodot(dispenser.Mount)), ToN(ship.LinearVelocity + kick),
                              dispenser.Definition.DecoyLifetimeS, dispenser.Definition.Effectiveness);
        return true;
    }

    /// <summary>Missiles homing on this ship (not decoyed): count and nearest range.</summary>
    public (int Count, float NearestM) IncomingMissiles(ShipController ship) => Of(ship).Missiles.Incoming(IdOf(ship), ToN(ship.GlobalPosition));
    /// <summary>Where the nearest missile homing on this ship is, if any.</summary>
    public Vector3? IncomingMissileAt(ShipController ship) => Of(ship).Missiles.NearestIncoming(IdOf(ship), ToN(ship.GlobalPosition)) is { } m ? new Vector3(m.X, m.Y, m.Z) : null;

    readonly Dictionary<ShipController, (double At, int Source)> _lastHit = new();

    /// <summary>How long since this ship was last hit by fire, and where the shooter is now (if it's still in play).</summary>
    public (float SinceS, Vector3? ShooterAt) LastHit(ShipController ship) =>
        _lastHit.TryGetValue(ship, out var h)
            ? ((float)(_time - h.At), ShipById(h.Source) is { Visible: true } s && !s.State.Destroyed && WorldOrigin.Together(s, ship) ? s.GlobalPosition : null)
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
        foreach (var rock in Of(asker).RockBounds) _hazards.Add(rock with { Velocity = still });
        foreach (var s in _ships)
        {
            if (s == asker || s.State.Destroyed || !s.Visible || !s.CanProcess() || !WorldOrigin.Together(s, asker)) continue;
            var h = s.State.Definition.Hull;
            _hazards.Add(new Obstacle(ToN(s.GlobalPosition), 0.5f * MathF.Sqrt(h.Width * h.Width + h.Height * h.Height + h.Length * h.Length),
                                      ToN(s.LinearVelocity - frameVelocity)));
        }
        foreach (var node in GetTree().GetNodesInGroup(Wreck.Group)) // drifting hulks (TD-081)
            if (node is Wreck w && w.Visible && w.CanProcess() && WorldOrigin.Together(w, asker))
                _hazards.Add(new Obstacle(ToN(w.GlobalPosition), w.RadiusM, ToN(w.LinearVelocity - frameVelocity)));
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station && station != except && WorldOrigin.Together(station, asker) && station.GetChildCount() > 0 && station.GetChild<Node3D>(0).Visible)
                _hazards.Add(new Obstacle(ToN(station.GlobalPosition), station.BoundingRadiusM, ToN(station.RelativeVelocity - frameVelocity)));
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_hazards);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _time += delta;
        if (_arenas.Count > WorldOrigin.All.Count) foreach (var gone in _arenas.Keys.Where(b => !WorldOrigin.All.Contains(b)).ToList()) _arenas.Remove(gone);
        foreach (var bubble in WorldOrigin.All) Step(bubble, dt);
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

    /// <summary>One tick of fire, hits and sensors among the ships of one bubble.</summary>
    void Step(Bubble bubble, float dt)
    {
        var arena = In(bubble);
        // A field came into play, was parked or unloaded, or rides on something that moves (a station's orbit): refresh the rocks.
        if (VisibleFields(bubble) != arena.VisibleFields || Fields(bubble).Any(f => !f.FloatingOrigin && f.IsVisibleInTree())) RebuildRocks(bubble);
        int count = 0, sensorCount = 0, trackCount = 0;
        for (int id = 0; id < _ships.Count; id++)
        {
            var ship = _ships[id];
            if (WorldOrigin.Of(ship) != bubble) continue;
            var t = ship.GlobalTransform;
            if (!ship.State.Destroyed && ship.Visible && ship.State.Drive?.State != Simulation.Ships.LongRangeDrive.DriveState.Cruising) // mid-jump: out of combat
            {
                var hull = ship.State.Definition.Hull;
                _targets[count++] = new HitTarget(id, ToN(t.Origin), ToN(t.Basis.GetRotationQuaternion()),
                                                  new NVector3(hull.Width, hull.Height, hull.Length) * 0.5f, ToN(ship.LinearVelocity));
                _sensorTargets[sensorCount++] = new SensorTarget(id, ToN(t.Origin), ToN(ship.LinearVelocity), ship.State.Signature);
                _tracks[trackCount++] = new MissileTrack(id, ToN(t.Origin), ToN(ship.LinearVelocity));
            }
            bool pilot = _firing.Contains(ship);
            if (pilot || ship.State.Turrets.Any(_turretFiring.Contains)) Fire(id, ship, t, pilot);
        }

        _hits.Clear();
        _obstacleHits.Clear();
        arena.Projectiles.Step(dt, _targets.AsSpan(0, count), _hits, arena.Obstacles, _obstacleHits);
        foreach (var p in _obstacleHits)
        {
            if (bubble.IsMain) ObstacleHit?.Invoke(ToGodot(p));
            Burst?.Invoke(bubble, ToGodot(p), null);
        }
        foreach (var hit in _hits) _ships[hit.TargetId].State.ApplyHit(hit.LocalPoint, hit.Damage, hit.OwnerId);

        _detonations.Clear();
        arena.Missiles.Step(dt, _tracks.AsSpan(0, trackCount), _detonations, arena.Obstacles);
        foreach (var d in _detonations)
        {
            var at = ToGodot(d.Position);
            if (d.TargetId >= 0 && d.Damage > 0f)
            {
                var target = _ships[d.TargetId];
                target.State.ApplyHit(ToN(target.GlobalTransform.AffineInverse() * at), d.Damage, d.OwnerId);
            }
            if (bubble.IsMain) MissileDetonated?.Invoke(at, d.TargetId >= 0);
            Burst?.Invoke(bubble, at, d.TargetId >= 0);
        }

        for (int id = 0; id < _ships.Count; id++)
        {
            if (WorldOrigin.Of(_ships[id]) != bubble) continue;
            var t = _ships[id].GlobalTransform;
            _ships[id].State.UpdateSensors(id, ToN(t.Origin), ToN(-t.Basis.Z), _sensorTargets.AsSpan(0, sensorCount), dt);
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
            Of(ship).Projectiles.Spawn(new Projectile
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
