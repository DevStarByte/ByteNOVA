using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Balances reactor supply against consumer demand each tick.
/// shortcut: uniform brownout (every consumer gets the same fraction); add priorities/power triangle with combat energy management.
/// </summary>
public sealed class PowerBus
{
    public float Supply { get; private set; }
    public float Demand { get; private set; }
    /// <summary>Fraction of requested power actually delivered, 0..1.</summary>
    public float Satisfaction { get; private set; } = 1f;
    public float Delivered => MathF.Min(Supply, Demand);

    public void Resolve(float supply, float demand)
    {
        Supply = MathF.Max(0f, supply);
        Demand = MathF.Max(0f, demand);
        Satisfaction = Demand <= 0f ? 1f : MathF.Min(1f, Supply / Demand);
    }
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

    public void Step(float heatInW, float heatOutW, float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        HeatIn = heatInW;
        HeatOut = heatOutW;
        Temperature = MathF.Max(SpaceTemperatureK, Temperature + (heatInW - heatOutW) / HeatCapacity * dt);
    }
}
