using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>Power priority tiers, served in order until supply runs out.</summary>
public enum PowerTier
{
    /// <summary>Radiator pumps and other always-on hull systems.</summary>
    Essential = 0,
    Propulsion = 1,
    Shields = 2,
    /// <summary>Sensors and the weapon capacitor.</summary>
    Systems = 3,
}

/// <summary>Ship operating mode; see <see cref="ShipState.Mode"/>.</summary>
public enum ShipMode { Flight, Nav, Scan, Mining }

/// <summary>Power presets (keys 1/2/3): each sets the pilot's serve order (<see cref="ShipState.PowerOrder"/>).</summary>
public enum PowerMode
{
    /// <summary>Propulsion, then shields, then sensors/weapons.</summary>
    Balanced,
    /// <summary>Shields first, then propulsion, then sensors/weapons.</summary>
    Shields,
    /// <summary>Sensors/weapons first, then propulsion, then shields.</summary>
    Weapons,
}

/// <summary>
/// Allocates reactor supply to consumers by priority: each tier is served fully before the next gets anything.
/// Within a tier, consumers share a shortfall evenly.
/// </summary>
public sealed class PowerBus
{
    public const int TierCount = 4;

    readonly float[] _demand = new float[TierCount];
    readonly float[] _satisfaction = { 1f, 1f, 1f, 1f };
    readonly float[] _available = new float[TierCount];

    public float Supply { get; private set; }
    public float Demand { get; private set; }
    public float Delivered { get; private set; }
    /// <summary>Overall fraction of requested power delivered, 0..1 (for displays).</summary>
    public float Satisfaction => Demand <= 0f ? 1f : Delivered / Demand;

    public float TierSatisfaction(PowerTier tier) => _satisfaction[(int)tier];
    public float TierDemand(PowerTier tier) => _demand[(int)tier];
    /// <summary>Power left for this tier after all higher-priority tiers were served (independent of the tier's own demand).</summary>
    public float TierAvailable(PowerTier tier) => _available[(int)tier];

    static readonly PowerTier[][] Orders =
    {
        new[] { PowerTier.Essential, PowerTier.Propulsion, PowerTier.Shields, PowerTier.Systems },
        new[] { PowerTier.Essential, PowerTier.Shields, PowerTier.Propulsion, PowerTier.Systems },
        new[] { PowerTier.Essential, PowerTier.Systems, PowerTier.Propulsion, PowerTier.Shields },
    };

    /// <summary>Tiers in the order the preset <paramref name="mode"/> serves them (Essential is always first).</summary>
    public static ReadOnlySpan<PowerTier> ServeOrder(PowerMode mode) => Orders[(int)mode];

    /// <summary>True if this serves every tier exactly once with Essential first (the only orders a ship accepts).</summary>
    public static bool IsServeOrder(ReadOnlySpan<PowerTier> order)
    {
        if (order.Length != TierCount || order[0] != PowerTier.Essential) return false;
        int seen = 0;
        foreach (var tier in order)
        {
            if (!Enum.IsDefined(tier) || (seen & (1 << (int)tier)) != 0) return false;
            seen |= 1 << (int)tier;
        }
        return true;
    }

    /// <param name="demandByTier">Requested watts per <see cref="PowerTier"/>, indexed by tier.</param>
    /// <param name="order">Serve order (<see cref="IsServeOrder"/>); empty means the Balanced preset.</param>
    public void Resolve(float supply, ReadOnlySpan<float> demandByTier, ReadOnlySpan<PowerTier> order = default)
    {
        if (order.IsEmpty) order = ServeOrder(PowerMode.Balanced);
        else if (!IsServeOrder(order)) throw new ArgumentException("Power serve order must list every tier once, Essential first", nameof(order));
        Supply = MathF.Max(0f, supply);
        float remaining = Supply, demand = 0f;
        foreach (var tier in order)
        {
            int t = (int)tier;
            float d = t < demandByTier.Length ? MathF.Max(0f, demandByTier[t]) : 0f;
            _available[t] = remaining;
            float sat = d <= 0f ? 1f : MathF.Min(1f, remaining / d);
            remaining = MathF.Max(0f, remaining - d * sat);
            _demand[t] = d;
            _satisfaction[t] = sat;
            demand += d;
        }
        Demand = demand;
        Delivered = Supply - remaining;
    }

    /// <summary>Single-tier convenience: all demand at <see cref="PowerTier.Essential"/>.</summary>
    public void Resolve(float supply, float demand) => Resolve(supply, stackalloc float[] { demand });
}

/// <summary>Lumped-capacity heat model of the whole ship.</summary>
public sealed class ThermalModel
{
    public const float SpaceTemperatureK = 2.7f;

    public float HeatCapacity { get; }
    public float Temperature { get; private set; }
    public float HeatIn { get; private set; }
    public float HeatOut { get; private set; }

    public ThermalModel(float heatCapacityJPerK, float temperatureK)
    {
        HeatCapacity = heatCapacityJPerK;
        Temperature = temperatureK;
    }

    internal void Reset(float temperatureK) => Temperature = MathF.Max(SpaceTemperatureK, temperatureK);

    public void Step(float heatInW, float heatOutW, float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        HeatIn = heatInW;
        HeatOut = heatOutW;
        Temperature = MathF.Max(SpaceTemperatureK, Temperature + (heatInW - heatOutW) / HeatCapacity * dt);
    }
}
