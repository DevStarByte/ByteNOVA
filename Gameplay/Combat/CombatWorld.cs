using System;
using System.Collections.Generic;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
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

    readonly ProjectileSystem _projectiles = new();
    readonly List<ProjectileHit> _hits = new();
    readonly List<ShipController> _ships = new();
    readonly HashSet<ShipController> _firing = new();
    readonly List<ShipEvent> _drained = new();
    HitTarget[] _targets = Array.Empty<HitTarget>();
    SensorTarget[] _sensorTargets = Array.Empty<SensorTarget>();

    public IReadOnlyList<Projectile> Projectiles => _projectiles.Live;
    public IReadOnlyList<ShipController> Ships => _ships;

    /// <summary>Every ship event, once, after each physics tick (presentation subscribes: effects, audio, HUD, shake).</summary>
    public event Action<ShipController, ShipEvent>? ShipEventRaised;

    public override void _Ready()
    {
        foreach (var node in GetTree().GetNodesInGroup(ShipGroup)) _ships.Add((ShipController)node);
        _targets = new HitTarget[_ships.Count];
        _sensorTargets = new SensorTarget[_ships.Count];
    }

    public int IdOf(ShipController ship) => _ships.IndexOf(ship);
    public ShipController? ShipById(int id) => id >= 0 && id < _ships.Count ? _ships[id] : null;

    /// <summary>Hold the trigger for this physics tick (call every tick while firing).</summary>
    public void SetFiring(ShipController ship, bool firing)
    {
        if (firing) _firing.Add(ship); else _firing.Remove(ship);
    }

    public bool BeginLock(ShipController ship)
    {
        var t = ship.GlobalTransform;
        return ship.State.BeginLock(ToN(t.Origin), ToN(-t.Basis.Z));
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        int count = 0, sensorCount = 0;
        for (int id = 0; id < _ships.Count; id++)
        {
            var ship = _ships[id];
            var t = ship.GlobalTransform;
            if (!ship.State.Destroyed && ship.Visible)
            {
                var hull = ship.State.Definition.Hull;
                _targets[count++] = new HitTarget(id, ToN(t.Origin), ToN(t.Basis.GetRotationQuaternion()),
                                                  new NVector3(hull.Width, hull.Height, hull.Length) * 0.5f);
                _sensorTargets[sensorCount++] = new SensorTarget(id, ToN(t.Origin), ToN(ship.LinearVelocity), hull.Signature);
            }
            if (_firing.Contains(ship)) Fire(id, ship, t);
        }

        _hits.Clear();
        _projectiles.Step(dt, _targets.AsSpan(0, count), _hits);
        foreach (var hit in _hits) _ships[hit.TargetId].State.ApplyHit(hit.LocalPoint, hit.Damage, hit.OwnerId);

        for (int id = 0; id < _ships.Count; id++)
        {
            var t = _ships[id].GlobalTransform;
            _ships[id].State.UpdateSensors(id, ToN(t.Origin), ToN(-t.Basis.Z), _sensorTargets.AsSpan(0, sensorCount), dt);
        }

        foreach (var ship in _ships)
        {
            _drained.Clear();
            ship.State.Events.DrainTo(_drained);
            foreach (var e in _drained) ShipEventRaised?.Invoke(ship, e);
        }
    }

    void Fire(int id, ShipController ship, Transform3D t)
    {
        foreach (var weapon in ship.State.Weapons)
        {
            if (!ship.State.TryFire(weapon)) continue;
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
            });
        }
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static NQuaternion ToN(Quaternion q) => new(q.X, q.Y, q.Z, q.W);
}
