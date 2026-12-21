using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Mining;

/// <summary>
/// What a belt's rocks are made of (Data/Asteroids/*.json): bulk density and, per commodity, the range of its mass
/// fraction. The rest is silicate waste that the cutter leaves behind.
/// </summary>
public sealed class BeltDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public float DensityKgPerM3 { get; set; }
    public List<YieldDefinition> Yields { get; set; } = new();

    public sealed class YieldDefinition
    {
        public string Commodity { get; set; } = "";
        public float MinFraction { get; set; }
        public float MaxFraction { get; set; }
    }

    public static BeltDefinition FromJson(string json, string source)
    {
        var belt = JsonSerializer.Deserialize<BeltDefinition>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty");
        if (!(belt.DensityKgPerM3 > 0f)) throw new InvalidOperationException($"{source}: densityKgPerM3 must be positive");
        if (belt.Yields.Any(y => string.IsNullOrWhiteSpace(y.Commodity) || !(y.MinFraction >= 0f) || !(y.MaxFraction >= y.MinFraction)))
            throw new InvalidOperationException($"{source}: every yield needs a commodity and 0 <= minFraction <= maxFraction");
        if (belt.Yields.Sum(y => y.MaxFraction) > 1f) throw new InvalidOperationException($"{source}: yields can't add up to more than the whole rock");
        if (belt.Yields.Select(y => y.Commodity).Distinct().Count() != belt.Yields.Count) throw new InvalidOperationException($"{source}: duplicate yield commodity");
        return belt;
    }
}

/// <summary>One rock: its mass and the mass fraction of each commodity in it (uniform through the rock).</summary>
public sealed class Rock
{
    public int Index { get; }
    public double InitialMassKg { get; }
    public double MassKg { get; internal set; }
    public IReadOnlyDictionary<string, float> Fractions { get; }

    internal Rock(int index, double massKg, IReadOnlyDictionary<string, float> fractions)
    {
        Index = index;
        InitialMassKg = massKg;
        MassKg = massKg;
        Fractions = fractions;
    }

    public double RemainingKg(string commodity) => Fractions.TryGetValue(commodity, out var f) ? MassKg * f : 0;
    /// <summary>Linear size relative to the untouched rock (mass ∝ size³).</summary>
    public float SizeScale => InitialMassKg <= 0 ? 0f : (float)Math.Cbrt(MassKg / InitialMassKg);
    public bool Depleted => MassKg <= 0;
}

/// <summary>
/// A belt field's rocks (TD-073): composition drawn deterministically per rock from the belt data and the field's seed,
/// mass from the rock's volume and the belt's density. Only what has been cut is state (and saved).
/// </summary>
public sealed class RockField
{
    readonly List<Rock> _rocks = new();
    readonly HashSet<int> _scanned = new();

    public BeltDefinition Belt { get; }
    public IReadOnlyList<Rock> Rocks => _rocks;
    /// <summary>Rocks whose composition the crew has measured (Scan mode).</summary>
    public IReadOnlyCollection<int> Scanned => _scanned;

    /// <param name="volumesM3">Each rock's volume, in field order.</param>
    public RockField(BeltDefinition belt, ulong seed, IReadOnlyList<double> volumesM3)
    {
        Belt = belt;
        for (int i = 0; i < volumesM3.Count; i++)
        {
            var fractions = new Dictionary<string, float>();
            for (int y = 0; y < belt.Yields.Count; y++)
            {
                var yield = belt.Yields[y];
                fractions[yield.Commodity] = yield.MinFraction + (yield.MaxFraction - yield.MinFraction) * Unit(seed, i, y);
            }
            _rocks.Add(new Rock(i, Math.Max(0, volumesM3[i]) * belt.DensityKgPerM3, fractions));
        }
    }

    /// <summary>Volume of a sphere-based rock stretched by its three scale factors (an ellipsoid), m³.</summary>
    public static double EllipsoidVolume(double a, double b, double c) => 4.0 / 3.0 * Math.PI * a * b * c;

    /// <summary>A uniform number in [0, 1) from (seed, rock, yield): splitmix64, so any machine gets the same belt.</summary>
    static float Unit(ulong seed, int rock, int yield)
    {
        ulong z = seed ^ ((ulong)(uint)rock * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)yield * 0xC2B2AE3D27D4EB4FUL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (float)((z >> 40) / (double)(1UL << 24));
    }

    public void MarkScanned(int index) { if (index >= 0 && index < _rocks.Count) _scanned.Add(index); }

    public void RestoreScanned(IEnumerable<int> indices)
    {
        _scanned.Clear();
        foreach (int i in indices) MarkScanned(i);
    }

    /// <summary>
    /// Cuts up to <paramref name="rockKg"/> from a rock and loads what's worth keeping into the hold. Cuts less if the hold
    /// can't take the yield (by volume) or the rock runs out. Returns the kg loaded per commodity.
    /// </summary>
    public Dictionary<string, double> Cut(int index, double rockKg, CargoHold hold, Func<string, CommodityDefinition> commodity)
    {
        var loaded = new Dictionary<string, double>();
        if (index < 0 || index >= _rocks.Count || !(rockKg > 0) || !double.IsFinite(rockKg)) return loaded;
        var rock = _rocks[index];
        double cut = Math.Min(rockKg, rock.MassKg);
        double m3PerKgRock = rock.Fractions.Sum(f => f.Value * commodity(f.Key).VolumePerTonneM3 / 1000.0);
        if (m3PerKgRock > 0) cut = Math.Min(cut, Math.Max(0, hold.FreeM3) / m3PerKgRock);
        if (!(cut > 0)) return loaded;
        rock.MassKg -= cut;
        if (rock.MassKg < 1e-6) rock.MassKg = 0;
        foreach (var (id, fraction) in rock.Fractions)
        {
            double kg = cut * fraction;
            if (kg <= 0) continue;
            hold.Add(commodity(id), kg / 1000.0);
            loaded[id] = kg;
        }
        return loaded;
    }

    /// <summary>Mass cut from each touched rock, by index (what a save needs).</summary>
    public Dictionary<int, double> CaptureCut() =>
        _rocks.Where(r => r.MassKg < r.InitialMassKg).ToDictionary(r => r.Index, r => r.InitialMassKg - r.MassKg);

    /// <summary>Sets how much has been cut from one rock (a co-op client mirroring the host, TD-079).</summary>
    public void SetCut(int index, double cutKg)
    {
        if (index < 0 || index >= _rocks.Count || !double.IsFinite(cutKg)) throw new InvalidOperationException($"Invalid rock depletion record ({index}: {cutKg})");
        var r = _rocks[index];
        r.MassKg = Math.Clamp(r.InitialMassKg - cutKg, 0, r.InitialMassKg);
    }

    public void RestoreCut(IReadOnlyDictionary<int, double> cut)
    {
        foreach (var r in _rocks) r.MassKg = r.InitialMassKg;
        foreach (var (index, kg) in cut)
        {
            if (index < 0 || index >= _rocks.Count || !double.IsFinite(kg)) throw new InvalidOperationException($"Invalid rock depletion record ({index}: {kg})");
            var r = _rocks[index];
            r.MassKg = Math.Clamp(r.InitialMassKg - kg, 0, r.InitialMassKg);
        }
    }
}
