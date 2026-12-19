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
    public PilotDecision Decide(Quaternion orientation, Vector3 position, Vector3 velocity, Contact? target, LockStatus lockStatus,
                                float muzzleSpeed, float dt, float incomingMissileM = float.PositiveInfinity)
    {
        if (dt > 0f && float.IsFinite(dt)) _time += dt;
        bool decoy = incomingMissileM < DecoyRangeM && _time - _lastDecoy >= DecoyIntervalS;
        if (decoy) _lastDecoy = _time;
        if (target is not { } t)
            return new PilotDecision(new FlightCommand(new Vector3(0f, 0f, -0.3f), new Vector3(0f, 0.25f, 0f)), Fire: false, RequestLock: false,
                                     DeployCountermeasure: decoy);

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
