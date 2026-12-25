using System;
using System.Linq;
using System.Numerics;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// When to abandon ship (TD-083). The Kestrel is a light fighter with no room for an escape pod, so the crew bail out
/// through the dorsal hatch in their suits and the suit's distress beacon calls for a pickup.
/// </summary>
public static class Evacuation
{
    /// <summary>Hull fraction below which the next hits can destroy the ship.</summary>
    public const float HullCritical = 0.15f;

    /// <summary>Why the ship should be abandoned now, or null if it is still a refuge.</summary>
    public static string? Doomed(ShipState s)
    {
        if (s.Destroyed) return null;
        if (s.HullHealth < HullCritical) return "HULL CRITICAL";
        if (!s.Components.Any(c => c.Definition is ReactorDefinition && !c.Destroyed)) return "REACTOR LOST";
        if (s.Fires is { Fires.Count: > 0 } && s.ExtinguisherAgentKg <= 0f) return "FIRE OUT OF CONTROL";
        return null;
    }

    /// <summary>Closing speed per metre still to go on a pickup approach, 1/s (slows smoothly to a stop).</summary>
    public const float ApproachGain = 0.2f;
    /// <summary>Fastest closing speed on a pickup approach, m/s (what reverse thrust can still stop).</summary>
    public const float MaxClosingMps = 40f;

    /// <summary>
    /// Raw-thrust command (flight assist off) that brings a ship's point (its hatch) to a drifting person and holds it there
    /// (TD-083): close along the line at a speed that falls off with distance, and null the velocity difference. Flown
    /// decoupled because assist only holds speeds within its limits of a reference frame, and near a planet the person may
    /// be in orbit km/s from it. Both vectors in the ship frame: <paramref name="offset"/> from the ship's point to the
    /// person, <paramref name="relativeVelocity"/> the ship's velocity minus the person's. No rotation: the ship keeps its attitude.
    /// </summary>
    public static FlightCommand ApproachCommand(Vector3 offset, Vector3 relativeVelocity, ShipState ship)
    {
        float d = offset.Length();
        var closing = d > 1e-3f && float.IsFinite(d) ? offset / d * MathF.Min(MaxClosingMps, ApproachGain * d) : Vector3.Zero;
        var force = (closing - (float.IsFinite(relativeVelocity.Length()) ? relativeVelocity : Vector3.Zero)) * (ship.Definition.Assist.LinearGain * ship.Mass);
        var l = ship.Limits;
        var c = new Vector3(force.X / l.Lateral, force.Y / l.Vertical, force.Z / (force.Z < 0f ? l.Forward : l.Reverse));
        return new FlightCommand(Vector3.Clamp(Finite(c), -Vector3.One, Vector3.One), Vector3.Zero);
    }

    static Vector3 Finite(Vector3 v) => new(float.IsFinite(v.X) ? v.X : 0f, float.IsFinite(v.Y) ? v.Y : 0f, float.IsFinite(v.Z) ? v.Z : 0f);
}
