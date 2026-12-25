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
    /// Flight-assist command that brings a ship's point (its hatch) to a drifting person and holds it there (TD-083):
    /// match their velocity, close along the line at a speed that falls off with distance. Both vectors in the ship
    /// frame: <paramref name="offset"/> from the ship's point to the person, <paramref name="personVelocity"/> relative
    /// to what flight assist holds against. No rotation: the ship keeps its attitude.
    /// </summary>
    public static FlightCommand ApproachCommand(Vector3 offset, Vector3 personVelocity, FlightAssistTuning fa)
    {
        float d = offset.Length();
        var desired = personVelocity + (d > 1e-3f ? offset / d * MathF.Min(MaxClosingMps, ApproachGain * d) : Vector3.Zero);
        var c = new Vector3(desired.X / fa.MaxLateralSpeed, desired.Y / fa.MaxVerticalSpeed,
                            desired.Z / (desired.Z < 0f ? fa.MaxForwardSpeed : fa.MaxReverseSpeed));
        return new FlightCommand(Vector3.Clamp(c, -Vector3.One, Vector3.One), Vector3.Zero);
    }
}
