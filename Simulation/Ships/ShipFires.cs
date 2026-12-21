using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A fire burning on a component inside a pressure zone.</summary>
public sealed class ShipFire
{
    public int Id { get; }
    public ComponentState Component { get; }
    public CabinZone Zone { get; }
    /// <summary>Where the crew can reach it from inside (on the zone's walkable box), ship frame.</summary>
    public Vector3 LocalPoint { get; }
    /// <summary>0..1 of <see cref="ShipFires.MaxHeatReleaseW"/>.</summary>
    public float Intensity { get; internal set; }
    /// <summary>What is left to burn (insulation, wiring, plastics), kg.</summary>
    public float FuelKg { get; internal set; }
    internal float SpreadTimerS;

    public float HeatReleaseW => Intensity * ShipFires.MaxHeatReleaseW;

    internal ShipFire(int id, ComponentState component, CabinZone zone, Vector3 localPoint, float intensity, float fuelKg)
    {
        Id = id;
        Component = component;
        Zone = zone;
        LocalPoint = localPoint;
        Intensity = intensity;
        FuelKg = fuelKg;
    }
}

/// <summary>
/// Fires aboard (TD-072). A fire needs a component inside a pressure zone. It grows while the zone's oxygen partial
/// pressure allows, burning oxygen and fuel into combustion products by the heat it releases (oxygen 13.1 MJ/kg,
/// Huggett; fuel 25 MJ/kg), heats the ship, eats its component, and after <see cref="SpreadAfterS"/> at strength catches
/// the nearest component within <see cref="SpreadRadiusM"/> in the same zone. It dies below
/// <see cref="MinOxygenPa"/> (venting starves it), when its fuel is gone, or under an extinguisher's CO₂.
/// </summary>
public sealed class ShipFires
{
    /// <summary>A fully involved component fire (an electronics bay or a cable run), W.</summary>
    public const float MaxHeatReleaseW = 60_000f;
    public const float OxygenEnergyJPerKg = 13.1e6f;
    public const float FuelEnergyJPerKg = 25e6f;
    /// <summary>Flaming combustion stops below this oxygen partial pressure (≈ 14 % at sea level).</summary>
    public const float MinOxygenPa = 14_000f;
    public const float StartIntensity = 0.15f;
    /// <summary>Intensity gained per second with full oxygen.</summary>
    public const float GrowthPerS = 0.08f;
    /// <summary>Intensity lost per second when starved (of oxygen or fuel).</summary>
    public const float StarveDecayPerS = 0.5f;
    public const float OutIntensity = 0.02f;
    public const float FuelKgPerFire = 3f;
    /// <summary>Share of its component's integrity a fully involved fire destroys per second.</summary>
    public const float DamageFractionPerS = 0.015f;
    public const float SpreadIntensity = 0.5f;
    public const float SpreadAfterS = 10f;
    public const float SpreadRadiusM = 2.5f;
    /// <summary>Intensity knocked down per kg of CO₂ on the fire.</summary>
    public const float KnockdownPerKg = 0.6f;

    /// <summary>A component that can burn: it sits in a pressure zone; Reach is where the crew gets at it.</summary>
    public readonly record struct Fuel(ComponentState Component, CabinZone Zone, Vector3 Mount, Vector3 Reach);

    readonly List<ShipFire> _fires = new();
    readonly IReadOnlyList<Fuel> _fuels;
    int _nextId;

    public IReadOnlyList<ShipFire> Fires => _fires;
    public IReadOnlyList<Fuel> Burnable => _fuels;

    public ShipFires(IReadOnlyList<Fuel> fuels) => _fuels = fuels;

    public bool CanBurn(ComponentState component) => _fuels.Any(f => f.Component == component);
    public bool IsBurning(ComponentState component) => _fires.Any(f => f.Component == component);
    public IEnumerable<ShipFire> In(CabinZone zone) => _fires.Where(f => f.Zone == zone);

    /// <summary>Starts a fire on a component, if it can burn and isn't already burning (then returns the existing one).</summary>
    public ShipFire? Ignite(ComponentState component, float intensity = StartIntensity, float fuelKg = FuelKgPerFire)
    {
        if (_fires.FirstOrDefault(f => f.Component == component) is { } burning) return burning;
        if (_fuels.FirstOrDefault(f => f.Component == component) is not { Component: not null } fuel) return null;
        if (fuel.Zone.OxygenPartialPressurePa < MinOxygenPa || !(fuelKg > 0f)) return null;
        var fire = new ShipFire(_nextId++, component, fuel.Zone, fuel.Reach, Math.Clamp(intensity, OutIntensity, 1f), fuelKg);
        _fires.Add(fire);
        return fire;
    }

    /// <summary>Advances every fire. Returns the heat they released this tick, W.</summary>
    public float Step(float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return 0f;
        float heat = 0f;
        for (int i = _fires.Count - 1; i >= 0; i--)
        {
            var fire = _fires[i];
            float pO2 = fire.Zone.OxygenPartialPressurePa;
            if (pO2 < MinOxygenPa || fire.FuelKg <= 0f) fire.Intensity -= StarveDecayPerS * dt;
            else
            {
                float nominal = CabinAtmosphere.NominalPressurePa * 0.2095f;
                fire.Intensity = MathF.Min(1f, fire.Intensity + GrowthPerS * Math.Clamp((pO2 - MinOxygenPa) / (nominal - MinOxygenPa), 0f, 1f) * dt);
            }
            if (fire.Intensity <= OutIntensity) { _fires.RemoveAt(i); continue; }

            float hrr = fire.HeatReleaseW;
            float fuel = MathF.Min(fire.FuelKg, hrr / FuelEnergyJPerKg * dt);
            CabinAtmosphere.Burn(fire.Zone, hrr / OxygenEnergyJPerKg * dt, fuel);
            fire.FuelKg -= fuel;
            fire.Component.Damage(fire.Component.Definition.Integrity * DamageFractionPerS * fire.Intensity * dt);
            heat += hrr;

            if (fire.Intensity < SpreadIntensity) continue;
            fire.SpreadTimerS += dt;
            if (fire.SpreadTimerS < SpreadAfterS) continue;
            fire.SpreadTimerS = 0f;
            var from = _fuels.First(f => f.Component == fire.Component).Mount;
            var next = _fuels.Where(f => f.Zone == fire.Zone && !f.Component.Destroyed && !IsBurning(f.Component)
                                         && Vector3.Distance(f.Mount, from) <= SpreadRadiusM)
                             .OrderBy(f => Vector3.Distance(f.Mount, from)).FirstOrDefault();
            if (next.Component != null) Ignite(next.Component);
        }
        return heat;
    }

    /// <summary>CO₂ on a fire: knocks it down and adds the gas to the zone. Returns true if it went out.</summary>
    public bool Spray(ShipFire fire, float agentKg)
    {
        if (!(agentKg > 0f) || !_fires.Contains(fire)) return false;
        fire.Intensity -= agentKg * KnockdownPerKg;
        CabinAtmosphere.AddInert(fire.Zone, agentKg);
        if (fire.Intensity > OutIntensity) return false;
        _fires.Remove(fire);
        return true;
    }

    internal void Clear() => _fires.Clear();
}
