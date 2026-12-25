using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A hole in the pressure hull. LocalPoint is where the crew can reach it from inside (ship frame).</summary>
public sealed class Breach
{
    public int Id { get; }
    public Vector3 LocalPoint { get; }
    public float AreaM2 { get; internal set; }
    /// <summary>The compartment it vents.</summary>
    public CabinZone Zone { get; }

    public Breach(int id, Vector3 localPoint, float areaM2, CabinZone zone)
    {
        Id = id;
        LocalPoint = localPoint;
        AreaM2 = areaM2;
        Zone = zone;
    }
}

/// <summary>One pressure compartment: its own air mass and breaches, at cabin temperature.</summary>
public sealed class CabinZone
{
    internal readonly List<Breach> BreachList = new();

    public string Id { get; }
    public string Name { get; }
    public float VolumeM3 { get; }
    /// <summary>Walkable box of the compartment (ship frame): breaches and crew are placed in a zone by these.</summary>
    public Vector3 Min { get; }
    public Vector3 Max { get; }
    public float AirMassKg { get; internal set; }
    /// <summary>Oxygen in the zone's air (part of <see cref="AirMassKg"/>), kg.</summary>
    public float OxygenKg { get; internal set; }
    /// <summary>Combustion products in the zone's air (smoke, CO, CO₂; part of <see cref="AirMassKg"/>), kg.</summary>
    public float SmokeKg { get; internal set; }
    /// <summary>Oxygen partial pressure, Pa: what a flame (and a lung) gets.</summary>
    public float OxygenPartialPressurePa
    {
        get
        {
            if (AirMassKg <= 0f) return 0f;
            float o2 = OxygenKg / CabinAtmosphere.MolarMassO2, rest = MathF.Max(0f, AirMassKg - OxygenKg) / CabinAtmosphere.MolarMassRest;
            return o2 + rest <= 0f ? 0f : PressurePa * o2 / (o2 + rest);
        }
    }
    public float SmokeDensityKgPerM3 => VolumeM3 <= 0f ? 0f : SmokeKg / VolumeM3;
    /// <summary>Unsafe to breathe: too little oxygen or too much smoke (the suit closes up and supplies its own).</summary>
    public bool Foul => OxygenPartialPressurePa < CabinAtmosphere.HypoxicOxygenPa || SmokeDensityKgPerM3 > CabinAtmosphere.SmokeLimitKgPerM3;
    public float NominalMassKg => CabinAtmosphere.NominalPressurePa * VolumeM3 / (CabinAtmosphere.GasConstantAir * CabinAtmosphere.CabinTemperatureK);
    public float PressurePa => VolumeM3 <= 0f ? 0f : AirMassKg * CabinAtmosphere.GasConstantAir * CabinAtmosphere.CabinTemperatureK / VolumeM3;
    public IReadOnlyList<Breach> Breaches => BreachList;
    public float BreachAreaM2 { get { float a = 0f; foreach (var b in BreachList) a += b.AreaM2; return a; } }
    /// <summary>Air escaping to space from this zone, kg/s.</summary>
    public float LeakRateKgPerS => CabinAtmosphere.ChokedFlowCoefficient * BreachAreaM2 * PressurePa;

    public CabinZone(string id, string name, float volumeM3, Vector3 min, Vector3 max)
    {
        Id = id;
        Name = name;
        VolumeM3 = MathF.Max(0f, volumeM3);
        Min = min;
        Max = max;
        AirMassKg = NominalMassKg;
        OxygenKg = AirMassKg * CabinAtmosphere.OxygenMassFraction;
    }

    /// <summary>Scales the whole mixture (leaks lose air of the zone's own composition).</summary>
    internal void Scale(float f)
    {
        AirMassKg *= f;
        OxygenKg *= f;
        SmokeKg *= f;
    }

    /// <summary>Moves <paramref name="kg"/> of this zone's mixture into <paramref name="to"/>.</summary>
    internal void MoveTo(CabinZone to, float kg)
    {
        if (!(kg > 0f) || AirMassKg <= 0f) return;
        float f = MathF.Min(1f, kg / AirMassKg), o2 = OxygenKg * f, smoke = SmokeKg * f;
        Scale(1f - f);
        to.AirMassKg += kg;
        to.OxygenKg += o2;
        to.SmokeKg += smoke;
    }

    /// <summary>An airlock chamber mid-cycle (TD-086): life support leaves it alone; its pump and fill do the work.</summary>
    public bool Cycling { get; internal set; }

    /// <summary>Distance from a point to this zone's box (0 inside).</summary>
    internal float DistanceTo(Vector3 p) => Vector3.Distance(p, Vector3.Clamp(p, Min, Max));
}

/// <summary>A pressure door between two zones. Air passes only through the open part of its opening.</summary>
public sealed class CabinDoor
{
    public string Id { get; }
    public CabinZone A { get; }
    public CabinZone B { get; }
    /// <summary>Clear opening when fully open, m².</summary>
    public float AreaM2 { get; }
    public float OpenSeconds { get; }
    /// <summary>Shuts itself when a zone it joins is holed (see TD-070).</summary>
    public bool AutoClose { get; }
    /// <summary>Commanded state: the panel moves toward it. A locked door can't be opened (it can still be shut).</summary>
    public bool Open { get => _open; set => _open = value && !Locked; }
    bool _open;
    /// <summary>Interlocked shut (an airlock's inner door while the chamber is cycling, TD-086).</summary>
    public bool Locked { get; internal set; }
    /// <summary>0 shut, 1 fully open; the flow area is <see cref="AreaM2"/> times this.</summary>
    public float OpenFraction { get; internal set; }
    /// <summary>Air moving through it last tick, kg/s (positive: from A to B).</summary>
    public float FlowKgPerS { get; internal set; }

    public CabinDoor(string id, CabinZone a, CabinZone b, float areaM2, float openSeconds, bool autoClose, bool open)
    {
        Id = id;
        A = a;
        B = b;
        AreaM2 = MathF.Max(0f, areaM2);
        OpenSeconds = MathF.Max(0.01f, openSeconds);
        AutoClose = autoClose;
        Open = open;
        OpenFraction = open ? 1f : 0f;
    }
}

/// <summary>
/// The ship's pressurised compartments (TD-042, zones TD-070). Each zone leaks through its breaches to vacuum by choked
/// orifice flow, ṁ = k·A·P (integrated exactly: exponential decay, stable for any dt). Zones exchange air only through
/// open doors, by compressible orifice flow (choked below the critical pressure ratio, subsonic above), never past
/// equal pressure. Life support refills the zones from one shared reserve.
/// </summary>
public sealed class CabinAtmosphere
{
    public const float NominalPressurePa = 101_325f;
    public const float GasConstantAir = 287.05f;
    public const float CabinTemperatureK = 293f;
    public const float Gamma = 1.4f;
    public const float DischargeCoefficient = 0.6f;
    /// <summary>Choked-flow coefficient for air through a sharp-edged hole (Cd 0.6, γ 1.4, 293 K), kg/s per m² per Pa.</summary>
    public const float ChokedFlowCoefficient = 0.0014167f;
    /// <summary>Below this downstream/upstream pressure ratio the flow through an opening is choked (γ 1.4).</summary>
    public const float CriticalPressureRatio = 0.5283f;
    /// <summary>Breaches closer than this merge into one (a second hit next to a hole widens it).</summary>
    public const float MergeDistanceM = 0.5f;
    /// <summary>Oxygen's share of fresh air by mass.</summary>
    public const float OxygenMassFraction = 0.2314f;
    public const float MolarMassO2 = 0.032f;
    /// <summary>Everything else in the mixture (nitrogen, argon, combustion products), roughly, kg/mol.</summary>
    public const float MolarMassRest = 0.0289f;
    /// <summary>Below this oxygen partial pressure air can't keep a person conscious for long (≈ 16 % at sea level).</summary>
    public const float HypoxicOxygenPa = 16_000f;
    /// <summary>Combustion products above this are toxic to breathe (CO and soot along with the CO₂), kg/m³.</summary>
    public const float SmokeLimitKgPerM3 = 0.01f;

    readonly List<CabinZone> _zones = new();
    readonly List<CabinDoor> _doors = new();
    readonly List<Breach> _breaches = new();
    int _nextId;

    public IReadOnlyList<CabinZone> Zones => _zones;
    public IReadOnlyList<CabinDoor> Doors => _doors;
    public float VolumeM3 => _zones.Sum(z => z.VolumeM3);
    public float AirMassKg => _zones.Sum(z => z.AirMassKg);
    public float ReserveKg { get; private set; }
    public float NominalMassKg => _zones.Sum(z => z.NominalMassKg);
    /// <summary>The lowest zone pressure (alarms: some compartment is venting). Use <see cref="PressureAt"/> for where someone is.</summary>
    public float PressurePa => _zones.Min(z => z.PressurePa);
    /// <summary>Every open breach, in every zone.</summary>
    public IReadOnlyList<Breach> Breaches => _breaches;
    public float BreachAreaM2 { get { float a = 0f; foreach (var b in _breaches) a += b.AreaM2; return a; } }
    /// <summary>Air escaping to space, all zones, kg/s.</summary>
    public float LeakRateKgPerS => _zones.Sum(z => z.LeakRateKgPerS);

    /// <summary>One open compartment of this volume (no doors).</summary>
    public CabinAtmosphere(float volumeM3, float reserveKg)
        : this(new[] { new CabinZone("cabin", "Cabin", volumeM3, new Vector3(float.MinValue), new Vector3(float.MaxValue)) }, Array.Empty<CabinDoor>(), reserveKg) { }

    public CabinAtmosphere(IEnumerable<CabinZone> zones, IEnumerable<CabinDoor> doors, float reserveKg)
    {
        _zones.AddRange(zones);
        _doors.AddRange(doors);
        if (_zones.Count == 0) throw new ArgumentException("A cabin needs at least one zone", nameof(zones));
        ReserveKg = MathF.Max(0f, reserveKg);
    }

    /// <summary>Builds the compartments a ship definition describes (one zone over the whole cabin if it lists none).</summary>
    public static CabinAtmosphere From(ShipDefinition.CabinDefinition cabin, float reserveKg)
    {
        if (cabin.Zones is not { Count: > 0 } defs)
            return new CabinAtmosphere(new[] { new CabinZone("cabin", "Cabin", cabin.VolumeM3, cabin.MinV, cabin.MaxV) }, Array.Empty<CabinDoor>(), reserveKg);
        var zones = defs.Select(z => new CabinZone(z.Id, z.Name, z.VolumeM3, z.MinV, z.MaxV)).ToList();
        var doors = cabin.Doors.Select(d => new CabinDoor(d.Id, zones.First(z => z.Id == d.Zones[0]), zones.First(z => z.Id == d.Zones[1]),
                                                          d.AreaM2, d.OpenS, d.AutoClose, d.Open));
        return new CabinAtmosphere(zones, doors, reserveKg);
    }

    /// <summary>The zone holding this ship-local point (the nearest one if it is in none).</summary>
    public CabinZone ZoneAt(Vector3 localPoint)
    {
        var best = _zones[0];
        float bestD = float.MaxValue;
        foreach (var z in _zones)
        {
            float d = z.DistanceTo(localPoint);
            if (d < bestD) (best, bestD) = (z, d);
        }
        return best;
    }

    public float PressureAt(Vector3 localPoint) => ZoneAt(localPoint).PressurePa;

    public CabinDoor? Door(string id) => _doors.FirstOrDefault(d => d.Id == id);

    public Breach AddBreach(Vector3 localPoint, float areaM2) => AddBreach(localPoint, areaM2, alarm: true);

    Breach AddBreach(Vector3 localPoint, float areaM2, bool alarm)
    {
        var zone = ZoneAt(localPoint);
        if (alarm) foreach (var d in _doors) if (d.AutoClose && (d.A == zone || d.B == zone)) d.Open = false; // decompression: shut the zone off
        foreach (var b in zone.BreachList)
            if (Vector3.Distance(b.LocalPoint, localPoint) < MergeDistanceM) { b.AreaM2 += areaM2; return b; }
        var breach = new Breach(_nextId++, localPoint, areaM2, zone);
        zone.BreachList.Add(breach);
        _breaches.Add(breach);
        return breach;
    }

    /// <summary>Patches up to <paramref name="areaM2"/> of a breach; removes it when closed. Returns the area sealed.</summary>
    public float Seal(Breach breach, float areaM2)
    {
        if (!(areaM2 > 0f) || !_breaches.Contains(breach)) return 0f;
        float sealed_ = MathF.Min(areaM2, breach.AreaM2);
        breach.AreaM2 -= sealed_;
        if (breach.AreaM2 <= 1e-7f)
        {
            _breaches.Remove(breach);
            breach.Zone.BreachList.Remove(breach);
        }
        return sealed_;
    }

    /// <summary>
    /// Mass flow through an opening from <paramref name="upPa"/> to <paramref name="downPa"/>, kg/s: compressible orifice
    /// flow, choked at or below the critical pressure ratio.
    /// </summary>
    public static float OrificeFlowKgPerS(float areaM2, float upPa, float downPa)
    {
        if (!(areaM2 > 0f) || !(upPa > downPa)) return 0f;
        float r = MathF.Max(0f, downPa) / upPa;
        if (r <= CriticalPressureRatio) return ChokedFlowCoefficient * areaM2 * upPa;
        float term = MathF.Pow(r, 2f / Gamma) - MathF.Pow(r, (Gamma + 1f) / Gamma);
        return DischargeCoefficient * areaM2 * upPa * MathF.Sqrt(2f * Gamma / ((Gamma - 1f) * GasConstantAir * CabinTemperatureK) * MathF.Max(0f, term));
    }

    /// <param name="refillKgPerS">What life support can deliver this tick (already scaled by its health and power).</param>
    public void Step(float dt, float refillKgPerS)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        foreach (var d in _doors)
        {
            d.OpenFraction = Math.Clamp(d.OpenFraction + (d.Open ? dt : -dt) / d.OpenSeconds, 0f, 1f);
            d.FlowKgPerS = 0f;
            float area = d.AreaM2 * d.OpenFraction;
            if (area <= 0f || d.A.VolumeM3 <= 0f || d.B.VolumeM3 <= 0f) continue;
            var (up, down) = d.A.PressurePa >= d.B.PressurePa ? (d.A, d.B) : (d.B, d.A);
            float equalUp = (up.AirMassKg + down.AirMassKg) * up.VolumeM3 / (up.VolumeM3 + down.VolumeM3);
            // shortcut: one explicit step per tick, clamped at equal pressure (no overshoot); upgrade to substeps if doors chain or ticks get long.
            float moved = MathF.Min(OrificeFlowKgPerS(area, up.PressurePa, down.PressurePa) * dt, MathF.Max(0f, up.AirMassKg - equalUp));
            up.MoveTo(down, moved);
            d.FlowKgPerS = (up == d.A ? moved : -moved) / dt;
        }
        foreach (var z in _zones)
        {
            float area = z.BreachAreaM2;
            if (area > 0f && z.VolumeM3 > 0f)
                z.Scale(MathF.Exp(-ChokedFlowCoefficient * area * GasConstantAir * CabinTemperatureK / z.VolumeM3 * dt));
        }
        if (refillKgPerS > 0f && float.IsFinite(refillKgPerS))
        {
            float volume = _zones.Sum(z => z.Cycling ? 0f : z.VolumeM3);
            foreach (var z in _zones) // a vent in every compartment, sized by volume
            {
                if (volume <= 0f) break;
                if (z.Cycling) continue; // an airlock chamber mid-cycle has its own pump and fill
                float share = refillKgPerS * dt * z.VolumeM3 / volume;
                float added = MathF.Min(MathF.Min(share, ReserveKg), MathF.Max(0f, z.NominalMassKg - z.AirMassKg));
                z.AirMassKg += added;
                z.OxygenKg += added * OxygenMassFraction;
                ReserveKg -= added;
                // Scrubbers: the same flow passes the filters (products out) and gets its oxygen topped up from the reserve.
                if (z.AirMassKg > 0f)
                {
                    float f = MathF.Min(1f, share / z.AirMassKg);
                    z.SmokeKg -= z.SmokeKg * f;
                    float makeup = MathF.Min(ReserveKg * OxygenMassFraction, MathF.Max(0f, OxygenMassFraction * z.AirMassKg - z.OxygenKg) * f);
                    z.OxygenKg += makeup;
                    ReserveKg -= makeup / OxygenMassFraction;
                }
            }
        }
    }

    public CabinZone? Zone(string id) => _zones.FirstOrDefault(z => z.Id == id);

    /// <summary>A pump draws up to <paramref name="kg"/> of a zone's air back into the reserve (scrubbed); returns what it moved.</summary>
    public float PumpToReserve(CabinZone zone, float kg)
    {
        if (!(kg > 0f) || !float.IsFinite(kg) || zone.AirMassKg <= 0f) return 0f;
        float moved = MathF.Min(kg, zone.AirMassKg);
        zone.Scale(1f - moved / zone.AirMassKg);
        ReserveKg += moved;
        return moved;
    }

    /// <summary>Dumps a zone's remaining air overboard (an airlock's last few kPa).</summary>
    public void Vent(CabinZone zone) => zone.Scale(0f);

    /// <summary>Fills a zone from the reserve with up to <paramref name="kg"/> of fresh air, never past nominal; returns what it added.</summary>
    public float FillFromReserve(CabinZone zone, float kg)
    {
        if (!(kg > 0f) || !float.IsFinite(kg)) return 0f;
        float added = MathF.Min(MathF.Min(kg, ReserveKg), MathF.Max(0f, zone.NominalMassKg - zone.AirMassKg));
        zone.AirMassKg += added;
        zone.OxygenKg += added * OxygenMassFraction;
        ReserveKg -= added;
        return added;
    }

    /// <summary>A flame in <paramref name="zone"/> turns <paramref name="oxygenKg"/> of its oxygen and <paramref name="fuelKg"/> of fuel into combustion products.</summary>
    internal static void Burn(CabinZone zone, float oxygenKg, float fuelKg)
    {
        oxygenKg = Math.Clamp(oxygenKg, 0f, zone.OxygenKg);
        zone.OxygenKg -= oxygenKg;
        zone.SmokeKg += oxygenKg + MathF.Max(0f, fuelKg);
        zone.AirMassKg += MathF.Max(0f, fuelKg);
    }

    /// <summary>Inert gas released into a zone (CO₂ from an extinguisher): dilutes the oxygen.</summary>
    internal static void AddInert(CabinZone zone, float kg) => zone.AirMassKg += MathF.Max(0f, kg);

    /// <summary>Restores saved air. <paramref name="zoneAirKg"/> null: the total is shared out by volume (saves before zones).</summary>
    internal void Restore(float airMassKg, float reserveKg, IEnumerable<(Vector3 Point, float Area)> breaches,
                          IReadOnlyList<float>? zoneAirKg = null, IReadOnlyList<bool>? doorsOpen = null,
                          IReadOnlyList<float>? zoneOxygenKg = null, IReadOnlyList<float>? zoneSmokeKg = null)
    {
        float nominal = NominalMassKg;
        for (int i = 0; i < _zones.Count; i++)
        {
            var z = _zones[i];
            float air = zoneAirKg != null && i < zoneAirKg.Count ? zoneAirKg[i] : (nominal > 0f ? airMassKg * z.NominalMassKg / nominal : 0f);
            z.AirMassKg = MathF.Max(0f, air);
            z.OxygenKg = zoneOxygenKg != null && i < zoneOxygenKg.Count ? Math.Clamp(zoneOxygenKg[i], 0f, z.AirMassKg) : z.AirMassKg * OxygenMassFraction;
            z.SmokeKg = zoneSmokeKg != null && i < zoneSmokeKg.Count ? Math.Clamp(zoneSmokeKg[i], 0f, z.AirMassKg - z.OxygenKg) : 0f;
            z.BreachList.Clear();
        }
        if (doorsOpen != null)
            for (int i = 0; i < _doors.Count && i < doorsOpen.Count; i++) { _doors[i].Open = doorsOpen[i]; _doors[i].OpenFraction = doorsOpen[i] ? 1f : 0f; }
        ReserveKg = MathF.Max(0f, reserveKg);
        _breaches.Clear();
        foreach (var (point, area) in breaches) if (area > 0f) AddBreach(point, area, alarm: false); // a restored hole is not a new decompression
    }
}
