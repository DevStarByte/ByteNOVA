using System;
using System.Collections.Generic;
using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A hole in the pressure hull. LocalPoint is where the crew can reach it from inside (ship frame).</summary>
public sealed class Breach
{
    public int Id { get; }
    public Vector3 LocalPoint { get; }
    public float AreaM2 { get; internal set; }

    public Breach(int id, Vector3 localPoint, float areaM2)
    {
        Id = id;
        LocalPoint = localPoint;
        AreaM2 = areaM2;
    }
}

/// <summary>
/// One pressurised compartment: air mass at cabin temperature, leaks through breaches to vacuum, refills from a reserve.
/// Leaks are choked flow through an orifice (cabin to vacuum is always choked): ṁ = k·A·P, which makes pressure decay
/// exponentially with time constant V / (k·R·T·A). Integrated exactly per tick, so it is stable for any dt.
/// </summary>
public sealed class CabinAtmosphere
{
    public const float NominalPressurePa = 101_325f;
    public const float GasConstantAir = 287.05f;
    public const float CabinTemperatureK = 293f;
    /// <summary>Choked-flow coefficient for air through a sharp-edged hole (Cd 0.6, γ 1.4, 293 K), kg/s per m² per Pa.</summary>
    public const float ChokedFlowCoefficient = 0.0014167f;
    /// <summary>Breaches closer than this merge into one (a second hit next to a hole widens it).</summary>
    public const float MergeDistanceM = 0.5f;

    readonly List<Breach> _breaches = new();
    int _nextId;

    public float VolumeM3 { get; }
    public float AirMassKg { get; private set; }
    public float ReserveKg { get; private set; }
    public float NominalMassKg => NominalPressurePa * VolumeM3 / (GasConstantAir * CabinTemperatureK);
    public float PressurePa => VolumeM3 <= 0f ? 0f : AirMassKg * GasConstantAir * CabinTemperatureK / VolumeM3;
    public IReadOnlyList<Breach> Breaches => _breaches;
    public float BreachAreaM2 { get { float a = 0f; foreach (var b in _breaches) a += b.AreaM2; return a; } }
    /// <summary>Air currently escaping, kg/s.</summary>
    public float LeakRateKgPerS => ChokedFlowCoefficient * BreachAreaM2 * PressurePa;

    public CabinAtmosphere(float volumeM3, float reserveKg)
    {
        VolumeM3 = MathF.Max(0f, volumeM3);
        ReserveKg = MathF.Max(0f, reserveKg);
        AirMassKg = NominalMassKg;
    }

    public Breach AddBreach(Vector3 localPoint, float areaM2)
    {
        foreach (var b in _breaches)
            if (Vector3.Distance(b.LocalPoint, localPoint) < MergeDistanceM) { b.AreaM2 += areaM2; return b; }
        var breach = new Breach(_nextId++, localPoint, areaM2);
        _breaches.Add(breach);
        return breach;
    }

    /// <summary>Patches up to <paramref name="areaM2"/> of a breach; removes it when closed. Returns the area sealed.</summary>
    public float Seal(Breach breach, float areaM2)
    {
        if (!(areaM2 > 0f) || !_breaches.Contains(breach)) return 0f;
        float sealed_ = MathF.Min(areaM2, breach.AreaM2);
        breach.AreaM2 -= sealed_;
        if (breach.AreaM2 <= 1e-7f) _breaches.Remove(breach);
        return sealed_;
    }

    /// <param name="refillKgPerS">What life support can deliver this tick (already scaled by its health and power).</param>
    public void Step(float dt, float refillKgPerS)
    {
        if (!(dt > 0f) || !float.IsFinite(dt) || VolumeM3 <= 0f) return;
        float area = BreachAreaM2;
        if (area > 0f)
        {
            float rate = ChokedFlowCoefficient * area * GasConstantAir * CabinTemperatureK / VolumeM3; // 1/s
            AirMassKg *= MathF.Exp(-rate * dt);
        }
        if (refillKgPerS > 0f && float.IsFinite(refillKgPerS))
        {
            float added = MathF.Min(MathF.Min(refillKgPerS * dt, ReserveKg), MathF.Max(0f, NominalMassKg - AirMassKg));
            AirMassKg += added;
            ReserveKg -= added;
        }
    }

    internal void Restore(float airMassKg, float reserveKg, IEnumerable<(Vector3 Point, float Area)> breaches)
    {
        AirMassKg = Math.Clamp(airMassKg, 0f, NominalMassKg);
        ReserveKg = MathF.Max(0f, reserveKg);
        _breaches.Clear();
        foreach (var (point, area) in breaches) if (area > 0f) AddBreach(point, area);
    }
}
