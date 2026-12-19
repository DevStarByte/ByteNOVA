using System;
using System.Collections.Generic;
using System.Numerics;
using ByteNOVA.Simulation.Flight;

namespace ByteNOVA.Simulation.Combat;

/// <summary>What an AI pilot does with the controls this tick: the same inputs a human pilot has.</summary>
public readonly record struct PilotDecision(FlightCommand Command, bool Fire, bool RequestLock, bool LaunchMissile = false,
                                           bool DeployCountermeasure = false);

/// <summary>
/// Dogfighting AI that flies a ship only through its normal controls (flight command, trigger, lock button), so AI ships
/// obey exactly the same flight model, power, heat, damage and sensor limits as the player (TD-032).
/// Points the nose at the lead point, holds a standoff range, jinks sideways, fires when locked and on target.
/// Deterministic: same inputs in the same order give the same decisions.
/// </summary>
public sealed class CombatPilot
{
    /// <summary>Beyond this the pilot closes at full speed.</summary>
    public float EngageRangeM { get; set; } = 900f;
    /// <summary>Inside this the pilot backs off.</summary>
    public float MinRangeM { get; set; } = 250f;
    public float MaxFireRangeM { get; set; } = 2500f;
    /// <summary>Fire only when the lead point is within this angle of the nose.</summary>
    public float FireConeDeg { get; set; } = 2f;
    /// <summary>Rotation command per unit of aim error (sine of the off-axis angle).</summary>
    public float TurnGain { get; set; } = 3f;
    public float JinkAmplitude { get; set; } = 0.7f;
    /// <summary>How far the pilot's aim wanders around the lead point (skill: 0 = perfect aim). Makes some rounds miss.</summary>
    public float AimWobbleDeg { get; set; } = 0.4f;
    /// <summary>Missiles go out only between these ranges (too close: no time to guide; too far: easy to dodge).</summary>
    public float MissileMinRangeM { get; set; } = 700f;
    public float MissileMaxRangeM { get; set; } = 4000f;
    /// <summary>Nose within this angle of the target before launching, so the seeker starts on it.</summary>
    public float MissileConeDeg { get; set; } = 10f;
    /// <summary>The pilot's own restraint between launches (the rack's reload is shorter).</summary>
    public float MissileIntervalS { get; set; } = 15f;
    /// <summary>Drop decoys when a missile homing on us is this close.</summary>
    public float DecoyRangeM { get; set; } = 1500f;
    public float DecoyIntervalS { get; set; } = 1f;
    /// <summary>Rocks the ship would pass within (radius + margin) of in this many seconds are steered around.</summary>
    public float AvoidLookaheadS { get; set; } = 6f;
    public float AvoidMarginM { get; set; } = 60f;
    /// <summary>Jink hard (full lateral and vertical thrust) while a missile homing on us is inside this range.</summary>
    public float EvadeRangeM { get; set; } = 2500f;

    float _time;
    float _lastMissile = float.NegativeInfinity, _lastDecoy = float.NegativeInfinity;

    /// <summary>Target choice: keep a locked hostile, otherwise the nearest hostile contact (never a friendly).</summary>
    public static Contact? PickTarget(IReadOnlyList<Contact> contacts, Contact? locked, Func<int, bool> isHostile)
    {
        if (locked is { } l && isHostile(l.Id)) return l;
        Contact? best = null;
        foreach (var c in contacts)
            if (isHostile(c.Id) && (best is not { } b || c.Distance < b.Distance)) best = c;
        return best;
    }

    /// <param name="orientation">Ship rotation (world from ship frame; ship frame -Z forward).</param>
    /// <param name="target">Contact to attack, or null to patrol.</param>
    /// <param name="incomingMissileM">Range of the nearest missile homing on this ship (∞ if none).</param>
    /// <param name="obstacles">Rocks to steer around (world frame).</param>
    public PilotDecision Decide(Quaternion orientation, Vector3 position, Vector3 velocity, Contact? target, LockStatus lockStatus,
                                float muzzleSpeed, float dt, float incomingMissileM = float.PositiveInfinity, ReadOnlySpan<Obstacle> obstacles = default,
                                Vector3? patrolPoint = null)
    {
        var decision = Attack(orientation, position, velocity, target, lockStatus, muzzleSpeed, dt, incomingMissileM, patrolPoint);
        var toLocal = Quaternion.Conjugate(orientation);
        // Survival first: a rock on the flight path overrides the attack, then missile evasion.
        if (AvoidanceDirection(position, velocity, obstacles, AvoidLookaheadS, AvoidMarginM) is { } escape)
        {
            var e = Vector3.Transform(escape, toLocal);
            var rotation = new Vector3(Math.Clamp(e.Y * TurnGain, -1f, 1f), Math.Clamp(-e.X * TurnGain, -1f, 1f), 0f);
            return decision with { Command = new FlightCommand(new Vector3(e.X, e.Y, 0.5f), rotation) }; // sidestep and brake
        }
        if (incomingMissileM < EvadeRangeM)
        {
            // Break the missile's line-of-sight geometry: hard lateral and vertical jinks at full forward thrust.
            var jink = new Vector3(MathF.Sign(MathF.Sin(_time * 1.7f)), MathF.Cos(_time * 1.1f), -1f);
            return decision with { Command = decision.Command with { Translation = jink } };
        }
        return decision;
    }

    /// <summary>
    /// World-frame unit direction away from the first rock the current velocity would carry the ship within
    /// (radius + margin) of inside the look-ahead time, or null if the path is clear.
    /// </summary>
    public static Vector3? AvoidanceDirection(Vector3 position, Vector3 velocity, ReadOnlySpan<Obstacle> obstacles, float lookaheadS, float marginM)
    {
        float speed2 = velocity.LengthSquared();
        if (speed2 < 1f) return null;
        float firstT = float.PositiveInfinity;
        Vector3? escape = null;
        foreach (var o in obstacles)
        {
            var c = o.Center - position;
            float t = Vector3.Dot(c, velocity) / speed2;
            if (t < 0f || t > lookaheadS || t >= firstT) continue;
            var miss = velocity * t - c; // from the rock's centre to our closest approach
            float clearance = o.Radius + marginM;
            if (miss.LengthSquared() >= clearance * clearance) continue;
            firstT = t;
            // Head-on: no side is better, pick one perpendicular to the velocity.
            escape = miss.LengthSquared() > 1f ? Vector3.Normalize(miss)
                   : Vector3.Normalize(Vector3.Cross(velocity, MathF.Abs(velocity.Y) < 0.9f * MathF.Sqrt(speed2) ? Vector3.UnitY : Vector3.UnitX));
        }
        return escape;
    }

    PilotDecision Attack(Quaternion orientation, Vector3 position, Vector3 velocity, Contact? target, LockStatus lockStatus,
                         float muzzleSpeed, float dt, float incomingMissileM, Vector3? patrolPoint)
    {
        if (dt > 0f && float.IsFinite(dt)) _time += dt;
        bool decoy = incomingMissileM < DecoyRangeM && _time - _lastDecoy >= DecoyIntervalS;
        if (decoy) _lastDecoy = _time;
        if (target is not { } t)
        {
            var rotation = new Vector3(0f, 0.25f, 0f); // no waypoint: slow circle
            if (patrolPoint is { } p && (p - position).LengthSquared() > 1f)
            {
                var to = Vector3.Normalize(Vector3.Transform(p - position, Quaternion.Conjugate(orientation)));
                rotation = new Vector3(Math.Clamp(to.Y * TurnGain, -1f, 1f), Math.Clamp(-to.X * TurnGain, -1f, 1f), 0f);
                if (to.Z > 0f && MathF.Abs(to.X) < 0.2f && MathF.Abs(to.Y) < 0.2f) rotation.Y = 1f; // waypoint behind: turn
            }
            return new PilotDecision(new FlightCommand(new Vector3(0f, 0f, -0.3f), rotation), Fire: false, RequestLock: false,
                                     DeployCountermeasure: decoy);
        }

        var aim = Gunnery.LeadPoint(position, velocity, t.Position, t.Velocity, muzzleSpeed) ?? t.Position;
        var toAim = aim - position;
        var local = toAim.LengthSquared() > 1e-6f ? Vector3.Normalize(Vector3.Transform(toAim, Quaternion.Conjugate(orientation))) : -Vector3.UnitZ;
        float wobble = MathF.Tan(AimWobbleDeg * MathF.PI / 180f);
        // Each axis swings through centre, so hits come in bursts: often up close, rarely at long range.
        local = Vector3.Normalize(local + new Vector3(MathF.Sin(_time * 1.3f), MathF.Sin(_time * 0.9f + 0.5f), 0f) * wobble);

        float pitchUp = Math.Clamp(local.Y * TurnGain, -1f, 1f);
        float yawLeft = Math.Clamp(-local.X * TurnGain, -1f, 1f);
        if (local.Z > 0f && MathF.Abs(local.X) < 0.2f && MathF.Abs(local.Y) < 0.2f) pitchUp = 1f; // dead astern: commit to a turn

        float range = t.Distance;
        float forward = range > EngageRangeM ? -1f : range < MinRangeM ? 0.6f : -0.2f; // translation Z: -1 = full forward
        float strafe = MathF.Sin(_time * 0.8f) * JinkAmplitude;

        float offAxisDeg = MathF.Acos(Math.Clamp(-local.Z, -1f, 1f)) * 180f / MathF.PI;
        bool fire = lockStatus == LockStatus.Locked && offAxisDeg < FireConeDeg && range < MaxFireRangeM;
        bool missile = lockStatus == LockStatus.Locked && offAxisDeg < MissileConeDeg && range >= MissileMinRangeM && range <= MissileMaxRangeM
                       && _time - _lastMissile >= MissileIntervalS;
        if (missile) _lastMissile = _time;
        return new PilotDecision(new FlightCommand(new Vector3(strafe, 0f, forward), new Vector3(pitchUp, yawLeft, 0f)),
                                 fire, RequestLock: lockStatus == LockStatus.None, missile, decoy);
    }
}
