using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Collision damage from the velocity change an impact forces on a ship (rock, ship, station).
/// Damage ∝ kinetic energy above a free "bump" threshold, so scrapes and docking nudges cost nothing and ramming a rock
/// at speed is lethal. Kestrel (26 t): 10 m/s ≈ 59 HP, 50 m/s ≈ 1620 HP, 100 m/s destroys it through full shields.
/// </summary>
public static class ImpactDamage
{
    /// <summary>Velocity change below which an impact does no damage, m/s.</summary>
    public const float SafeDeltaV = 3f;
    /// <summary>Kinetic energy per point of damage, J.</summary>
    public const float JoulesPerHitPoint = 20000f;

    public static float FromDeltaV(float mass, float deltaV)
    {
        if (!(mass > 0f) || !(deltaV > SafeDeltaV) || !float.IsFinite(deltaV) || !float.IsFinite(mass)) return 0f;
        return 0.5f * mass * (deltaV * deltaV - SafeDeltaV * SafeDeltaV) / JoulesPerHitPoint;
    }
}
