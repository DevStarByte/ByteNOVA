using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A fitted weapon: its component, the hardpoint carrying it, ammunition and refire timer.</summary>
public sealed class WeaponState
{
    public ComponentState Component { get; }
    public ComponentState Hardpoint { get; }
    public WeaponDefinition Definition => (WeaponDefinition)Component.Definition;
    /// <summary>Ship-local muzzle position.</summary>
    public Vector3 Muzzle { get; }
    public int Ammo { get; internal set; }
    public float Cooldown { get; internal set; }

    public WeaponState(ComponentState component, ComponentState hardpoint, Vector3 muzzle)
    {
        Component = component;
        Hardpoint = hardpoint;
        Muzzle = muzzle;
        Ammo = Definition.AmmoCapacity;
    }

    /// <summary>Damage to the weapon or its hardpoint slows the refire rate; either destroyed stops it.</summary>
    public float Efficiency => System.MathF.Min(Component.Efficiency, Hardpoint.Efficiency);
}
