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
/// Survival comes first: anything on the flight path inside the time to stop (rocks, ships, stations) is steered and
/// braked around; under fire or with a missile inbound it flies a maneuver picked from the situation and holds it.
/// Skill (<see cref="AimWobbleDeg"/>, <see cref="ReactionS"/>, <see cref="Evasion"/>) comes from faction data.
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
    /// <summary>Skill: how long a threat must last before the pilot reacts to it, s (also added to the avoidance look-ahead).</summary>
    public float ReactionS { get; set; }
    /// <summary>Skill: chance (0–1) that a threat gets an evasive maneuver rather than being sat through.</summary>
    public float Evasion { get; set; } = 1f;
    /// <summary>The ship's weakest braking acceleration without turning (reverse, lateral, vertical thrust / mass), m/s².</summary>
    public float StopAccelMps2 { get; set; } = float.PositiveInfinity;
    /// <summary>Hit within this long counts as being under fire, s.</summary>
    public float UnderFireS { get; set; } = 1.5f;
    /// <summary>Propellant left, as a fraction of a full tank (nothing refuels a ship yet).</summary>
    public float FuelFraction { get; set; } = 1f;
    /// <summary>Below this much propellant the pilot saves it: no evasive maneuvers, fights at <see cref="ReserveThrottle"/>.
    /// Avoidance keeps full authority.</summary>
    public float ReserveFraction { get; set; } = 0.25f;
    public float ReserveThrottle { get; set; } = 0.3f;

    public enum Maneuver { None, Break, BoostReverse }
    /// <summary>The evasive maneuver being flown (held until it is done, not re-picked every tick).</summary>
    public Maneuver Current => _maneuver;

    Maneuver _maneuver;
    float _maneuverStart, _maneuverUntil, _nextChoice, _threatSince = float.PositiveInfinity;
    Vector3 _threatDir;
    uint _rng = 2463534242u;

    /// <summary>Deterministic stream for the pilot's choices.</summary>
    float Roll01()
    {
        _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>The first thing on the flight path: which way to get clear, when we'd meet it, how fast we close, how it moves.</summary>
    public readonly record struct Avoidance(Vector3 Escape, float TimeS, float ClosingMps, Vector3 ObstacleVelocity);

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
    /// <param name="obstacles">Things to steer around (rocks, ships, stations), with their velocities in the same frame as ours.</param>
    /// <param name="sinceHitS">Time since this ship was last hit by fire, s (∞: not shot at).</param>
    /// <param name="shooterAt">Where whoever last hit us is, if known.</param>
    /// <param name="missileAt">Where the nearest missile homing on us is, if any.</param>
    public PilotDecision Decide(Quaternion orientation, Vector3 position, Vector3 velocity, Contact? target, LockStatus lockStatus,
                                float muzzleSpeed, float dt, float incomingMissileM = float.PositiveInfinity, ReadOnlySpan<Obstacle> obstacles = default,
                                Vector3? patrolPoint = null, float sinceHitS = float.PositiveInfinity, Vector3? shooterAt = null, Vector3? missileAt = null)
    {
        var decision = Attack(orientation, position, velocity, target, lockStatus, muzzleSpeed, dt, incomingMissileM, patrolPoint);
        var toLocal = Quaternion.Conjugate(orientation);
        // Survival first: something on the flight path overrides everything, then evasion.
        if (Avoid(position, velocity, obstacles, AvoidLookaheadS, AvoidMarginM, StopAccelMps2, ReactionS) is { } a)
        {
            var e = Vector3.Transform(a.Escape, toLocal);
            var rotation = new Vector3(Math.Clamp(e.Y * TurnGain, -1f, 1f), Math.Clamp(-e.X * TurnGain, -1f, 1f), 0f);
            // Brake against the closing motion; all-out once we're inside the time it takes to stop.
            var relative = velocity - a.ObstacleVelocity;
            var brake = relative.LengthSquared() > 1f ? Vector3.Transform(-Vector3.Normalize(relative), toLocal) : Vector3.Zero;
            float urgency = a.TimeS <= ReactionS + a.ClosingMps / StopAccelMps2 ? 1f : 0.5f;
            var push = e + brake * urgency;
            push = new Vector3(Math.Clamp(push.X, -1f, 1f), Math.Clamp(push.Y, -1f, 1f), Math.Clamp(push.Z, -1f, 1f));
            return decision with { Command = new FlightCommand(push, rotation) };
        }
        if (FuelFraction < ReserveFraction) // on the reserve: fight on, but make the propellant last
        {
            _maneuver = Maneuver.None;
            return decision with { Command = decision.Command with { Translation = decision.Command.Translation * ReserveThrottle } };
        }
        var threat = incomingMissileM < EvadeRangeM ? missileAt : sinceHitS < UnderFireS ? shooterAt : null;
        if (Evade(orientation, position, threat, incomingMissileM < EvadeRangeM) is { } command) return decision with { Command = command };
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
    public static Vector3? AvoidanceDirection(Vector3 position, Vector3 velocity, ReadOnlySpan<Obstacle> obstacles, float lookaheadS, float marginM) =>
        Avoid(position, velocity, obstacles, lookaheadS, marginM)?.Escape;

    /// <summary>
    /// The first obstacle our motion relative to it would bring within (radius + margin), looking ahead at least
    /// <paramref name="lookaheadS"/> and at least as long as it takes to react and stop at <paramref name="stopAccel"/>
    /// from the closing speed (×1.5 margin). Null if the path is clear.
    /// </summary>
    public static Avoidance? Avoid(Vector3 position, Vector3 velocity, ReadOnlySpan<Obstacle> obstacles, float lookaheadS, float marginM,
                                   float stopAccel = float.PositiveInfinity, float reactionS = 0f)
    {
        Avoidance? first = null;
        foreach (var o in obstacles)
        {
            var v = velocity - o.Velocity;
            float speed2 = v.LengthSquared();
            if (speed2 < 1f) continue;
            float closing = MathF.Sqrt(speed2);
            float look = MathF.Max(lookaheadS, reactionS + 1.5f * closing / stopAccel);
            var c = o.Center - position;
            float t = Vector3.Dot(c, v) / speed2;
            if (t < 0f || t > look || (first is { } f && t >= f.TimeS)) continue;
            var miss = v * t - c; // from its centre to our closest approach
            float clearance = o.Radius + marginM;
            if (miss.LengthSquared() >= clearance * clearance) continue;
            // Head-on: no side is better, pick one perpendicular to the motion.
            var escape = miss.LengthSquared() > 1f ? Vector3.Normalize(miss)
                       : Vector3.Normalize(Vector3.Cross(v, MathF.Abs(v.Y) < 0.9f * closing ? Vector3.UnitY : Vector3.UnitX));
            first = new Avoidance(escape, t, closing, o.Velocity);
        }
        return first;
    }

    /// <summary>
    /// Evasion: once a threat (the shooter, or the inbound missile) has lasted <see cref="ReactionS"/>, pick a maneuver
    /// for it (with chance <see cref="Evasion"/>) and fly it through. A missile or a shooter off to the side: break turn
    /// across its line (beam it). A shooter behind: boost straight out, then flip and burn back to make it overshoot.
    /// A shooter dead ahead is fought, not run from. Null when not maneuvering.
    /// </summary>
    FlightCommand? Evade(Quaternion orientation, Vector3 position, Vector3? threat, bool missile)
    {
        if (threat is null) _threatSince = float.PositiveInfinity;
        else if (float.IsPositiveInfinity(_threatSince)) _threatSince = _time;
        if (_maneuver != Maneuver.None && _time >= _maneuverUntil) _maneuver = Maneuver.None;
        var forward = Vector3.Transform(-Vector3.UnitZ, orientation);
        if (_maneuver == Maneuver.None && threat is { } at && _time - _threatSince >= ReactionS && _time >= _nextChoice
            && (at - position).LengthSquared() > 1f)
        {
            _nextChoice = _time + 1f; // a choice stands for a while: no dithering
            var dir = Vector3.Normalize(at - position);
            float ahead = Vector3.Dot(forward, dir);
            if ((missile || ahead < 0.7f) && Roll01() < Evasion)
            {
                _threatDir = dir;
                _maneuver = !missile && ahead < -0.34f ? Maneuver.BoostReverse : Maneuver.Break; // behind: beyond ~110°
                _maneuverStart = _time;
                _maneuverUntil = _time + (_maneuver == Maneuver.Break ? 2f : 3f);
            }
        }
        var toLocal = Quaternion.Conjugate(orientation);
        switch (_maneuver)
        {
            case Maneuver.Break:
            {
                // Turn the nose square to the threat's line, on whichever side is nearer, and thrust that way.
                var across = forward - _threatDir * Vector3.Dot(forward, _threatDir);
                if (across.LengthSquared() < 0.01f) across = Vector3.Cross(_threatDir, MathF.Abs(_threatDir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
                var h = Vector3.Transform(Vector3.Normalize(across), toLocal);
                var rotation = new Vector3(Math.Clamp(h.Y * TurnGain, -1f, 1f), Math.Clamp(-h.X * TurnGain, -1f, 1f), 0f);
                return new FlightCommand(new Vector3(Math.Clamp(h.X * 2f, -1f, 1f), Math.Clamp(h.Y * 2f, -1f, 1f), -1f), rotation);
            }
            case Maneuver.BoostReverse:
                return _time - _maneuverStart < 1.2f
                    ? new FlightCommand(new Vector3(0f, 0f, -1f), Vector3.Zero)      // boost out of the guns' cone
                    : new FlightCommand(new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 0f)); // flip and burn back: it overshoots
            default:
                return null;
        }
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
