using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A fitted missile rack: missiles left and relaunch timer.</summary>
public sealed class MissileRackState
{
    public ComponentState Component { get; }
    public MissileRackDefinition Definition => (MissileRackDefinition)Component.Definition;
    /// <summary>Ship-local launch point.</summary>
    public Vector3 Muzzle { get; }
    public int Missiles { get; internal set; }
    public float Cooldown { get; internal set; }

    public MissileRackState(ComponentState component, Vector3 muzzle)
    {
        Component = component;
        Muzzle = muzzle;
        Missiles = Definition.Missiles;
    }
}

/// <summary>A fitted decoy dispenser: charges left and reload timer.</summary>
public sealed class CountermeasureState
{
    public ComponentState Component { get; }
    public CountermeasureDefinition Definition => (CountermeasureDefinition)Component.Definition;
    public Vector3 Mount { get; }
    public int Charges { get; internal set; }
    public float Cooldown { get; internal set; }

    public CountermeasureState(ComponentState component, Vector3 mount)
    {
        Component = component;
        Mount = mount;
        Charges = Definition.Charges;
    }
}
