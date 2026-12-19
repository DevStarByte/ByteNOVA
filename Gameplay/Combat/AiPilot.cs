using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// Puts a <see cref="CombatPilot"/> at the controls of an ordinary ship (the same scene and data the player flies).
/// It only writes what a pilot can: flight command, trigger, lock request. Attacks its locked hostile, else the nearest hostile.
/// When the ship is destroyed it goes dark and respawns factory-fresh at its start point after <see cref="RespawnSeconds"/>.
/// shortcut: no crew body sits in the seat yet; add NPC crew later.
/// </summary>
public partial class AiPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 10f;
    /// <summary>Seconds before this pilot joins the fight (ship hidden until then): staggers the pirates into waves.</summary>
    [Export] public float StartDelayS { get; set; }

    readonly CombatPilot _pilot = new();
    Transform3D _spawn;
    double _deadFor;

    public override void _Ready()
    {
        _spawn = Ship.GlobalTransform;
        World.Universe.WorldOrigin.Shifted += OnOriginShifted;
        Ship.FlightAssist = true;
    }

    public override void _ExitTree() => World.Universe.WorldOrigin.Shifted -= OnOriginShifted;

    void OnOriginShifted(Vector3 by) => _spawn.Origin -= by; // shortcut: fixed respawn point, until the world decides where ships come back

    public override void _PhysicsProcess(double delta)
    {
        if (StartDelayS > 0f)
        {
            StartDelayS -= (float)delta;
            Ship.Visible = StartDelayS <= 0f; // hidden ships are neither seen nor hit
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
        state.WeaponGroup = 1; // guns only: one muzzle velocity, so one lead point is right for every round fired
        float muzzleSpeed = state.AimMuzzleVelocity ?? 1000f;
        var q = t.Basis.GetRotationQuaternion();
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity),
                                     CombatPilot.PickTarget(sensors.Contacts, sensors.LockedContact, id => Combat.AreHostile(Ship, id)), sensors.LockStatus, muzzleSpeed, (float)delta,
                                     Combat.IncomingMissiles(Ship).NearestM, Combat.RockBounds);
        Ship.Command = decision.Command;
        Combat.SetFiring(Ship, decision.Fire);
        if (decision.RequestLock) Combat.BeginLock(Ship, hostileOnly: true);
        if (decision.LaunchMissile) Combat.LaunchMissile(Ship);
        if (decision.DeployCountermeasure) Combat.DeployCountermeasure(Ship);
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

        Ship.ResetToFactory(_spawn);
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
