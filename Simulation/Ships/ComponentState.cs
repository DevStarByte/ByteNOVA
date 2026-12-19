using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>Runtime state of one fitted component. Persistent across the session; later saved with the ship.</summary>
public sealed class ComponentState
{
    /// <summary>Health at or above which a component works at full efficiency; below it, output falls linearly to 0.</summary>
    public const float FullEfficiencyHealth = 0.5f;

    public ComponentDefinition Definition { get; }
    public string Slot { get; }
    public float Integrity { get; private set; }

    public ComponentState(ComponentDefinition definition, string slot)
    {
        Definition = definition;
        Slot = slot;
        Integrity = definition.Integrity;
    }

    public float Health => Integrity / Definition.Integrity;
    public bool Destroyed => Integrity <= 0f;

    /// <summary>Degradation hook: fraction of rated output this component can deliver given its damage.</summary>
    public float Efficiency => Math.Clamp(Health / FullEfficiencyHealth, 0f, 1f);

    public void Damage(float amount) => Integrity = MathF.Max(0f, Integrity - MathF.Max(0f, amount));
    internal void SetIntegrity(float integrity) => Integrity = Math.Clamp(integrity, 0f, Definition.Integrity);
    public void Repair(float amount) => Integrity = MathF.Min(Definition.Integrity, Integrity + MathF.Max(0f, amount));
}
