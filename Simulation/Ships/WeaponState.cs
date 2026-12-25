using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A fitted weapon: its component, the hardpoint carrying it, ammunition and refire timer.</summary>
public sealed class WeaponState
{
    public ComponentState Component { get; }
    public ComponentState Hardpoint { get; }
    public WeaponDefinition Definition => (WeaponDefinition)Component.Definition;
    /// <summary>Ship-local muzzle position (on a turret, where the turret has carried it).</summary>
    public Vector3 Muzzle => Turret?.Carry(_mount) ?? _mount;
    readonly Vector3 _mount;
    /// <summary>The turret this weapon is on (its gunner fires it), or null for a fixed gun the pilot fires (TD-086).</summary>
    public TurretState? Turret { get; internal set; }
    public int Ammo { get; internal set; }
    public float Cooldown { get; internal set; }
    /// <summary>Fire group (1 or 2); see <see cref="ShipState.WeaponGroup"/>.</summary>
    public int Group { get; }

    public WeaponState(ComponentState component, ComponentState hardpoint, Vector3 muzzle, int group = 1)
    {
        Component = component;
        Hardpoint = hardpoint;
        _mount = muzzle;
        Group = group;
        Ammo = Definition.AmmoCapacity;
    }

    /// <summary>Damage to the weapon or its hardpoint slows the refire rate; either destroyed stops it.</summary>
    public float Efficiency => System.MathF.Min(Component.Efficiency, Hardpoint.Efficiency);
}
