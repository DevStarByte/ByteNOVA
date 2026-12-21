using System;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// A flight suit's emergency oxygen. Below <see cref="BreathablePressurePa"/> the wearer breathes from the suit; above it
/// the suit refills from cabin air. Foul air (smoke, too little oxygen) also closes the suit up: no smoke gets to a
/// suited pilot until the suit runs dry (TD-072). When the suit runs dry the wearer has <see cref="ConsciousSeconds"/> of useful
/// consciousness, then is lost.
/// </summary>
public sealed class SuitOxygen
{
    public const float BreathablePressurePa = 50_000f;

    public float CapacityS { get; }
    public float ConsciousSeconds { get; }
    public float RefillRate { get; }
    public float RemainingS { get; private set; }
    /// <summary>Seconds without oxygen so far (0 while breathing).</summary>
    public float HypoxiaS { get; private set; }
    public bool OnSuitSupply { get; private set; }
    public bool Incapacitated => HypoxiaS >= ConsciousSeconds;

    public SuitOxygen(float capacityS = 600f, float consciousSeconds = 20f, float refillRate = 5f)
    {
        CapacityS = capacityS;
        ConsciousSeconds = consciousSeconds;
        RefillRate = refillRate;
        RemainingS = capacityS;
    }

    public void Step(float dt, float ambientPressurePa, bool foulAir = false)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        OnSuitSupply = foulAir || !(ambientPressurePa >= BreathablePressurePa);
        if (!OnSuitSupply)
        {
            RemainingS = MathF.Min(CapacityS, RemainingS + RefillRate * dt);
            HypoxiaS = MathF.Max(0f, HypoxiaS - dt * 2f); // recover as fast as it came on, roughly
            return;
        }
        float used = MathF.Min(RemainingS, dt);
        RemainingS -= used;
        if (used < dt) HypoxiaS += dt - used;
    }

    public void Reset()
    {
        RemainingS = CapacityS;
        HypoxiaS = 0f;
        OnSuitSupply = false;
    }
}
