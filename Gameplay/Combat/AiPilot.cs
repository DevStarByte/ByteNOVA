using System.Collections.Generic;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Ships;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// Puts a <see cref="CombatPilot"/> at the controls of an ordinary ship (the same scene and data the player flies).
/// It only writes what a pilot can: flight command, trigger, lock request. Attacks its locked contact, else the nearest.
/// When the ship is destroyed it goes dark and respawns factory-fresh at its start point after <see cref="RespawnSeconds"/>.
/// shortcut: no crew body sits in the seat and every contact is hostile; add NPC crew and factions later.
/// </summary>
public partial class AiPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 10f;

    readonly CombatPilot _pilot = new();
    Transform3D _spawn;
    double _deadFor;

    public override void _Ready()
    {
        _spawn = Ship.GlobalTransform;
        Ship.FlightAssist = true;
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
        float muzzleSpeed = state.Weapons.Count > 0 ? state.Weapons[0].Definition.MuzzleVelocityMps : 1000f;
        var q = t.Basis.GetRotationQuaternion();
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity),
                                     sensors.LockedContact ?? Nearest(sensors.Contacts), sensors.LockStatus, muzzleSpeed, (float)delta);
        Ship.Command = decision.Command;
        Combat.SetFiring(Ship, decision.Fire);
        if (decision.RequestLock) Combat.BeginLock(Ship);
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

        Ship.ReplaceState(new ShipState(Ship.State.Definition, Ship.Catalog)); // fresh hull, fuel, ammo
        Ship.GlobalTransform = _spawn;
        Ship.LinearVelocity = Vector3.Zero;
        Ship.AngularVelocity = Vector3.Zero;
        Ship.ResetPhysicsInterpolation();
        Ship.Visible = true;
    }

    static Contact? Nearest(IReadOnlyList<Contact> contacts)
    {
        Contact? best = null;
        foreach (var c in contacts)
            if (best is not { } b || c.Distance < b.Distance) best = c;
        return best;
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
