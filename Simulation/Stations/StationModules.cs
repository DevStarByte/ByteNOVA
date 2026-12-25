using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Stations;

/// <summary>The six station module types a player station is made of (TD-100).</summary>
public enum StationModuleKind { Core, Habitat, DockingRing, Storage, SolarRadiator, Smelter }

public static class StationModuleKinds
{
    static readonly Dictionary<string, StationModuleKind> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["core"] = StationModuleKind.Core,
        ["habitat"] = StationModuleKind.Habitat,
        ["docking_ring"] = StationModuleKind.DockingRing,
        ["storage"] = StationModuleKind.Storage,
        ["solar_radiator"] = StationModuleKind.SolarRadiator,
        ["smelter"] = StationModuleKind.Smelter,
    };

    public static bool TryParse(string? name, out StationModuleKind kind) => ByName.TryGetValue(name ?? "", out kind);
}

/// <summary>One module from Data/StationModules/*.json: its kit price, build time, materials, and what it adds to the station.</summary>
public sealed class StationModuleDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One of the <see cref="StationModuleKind"/> names: core, habitat, docking_ring, storage, solar_radiator, smelter.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Game seconds to build once every material is delivered.</summary>
    public double BuildSeconds { get; set; }
    /// <summary>Price of the construction kit at a station terminal, credits.</summary>
    public long KitPrice { get; set; }
    /// <summary>Materials consumed to build it, tonnes per commodity (metal, electronics; TD-076 goods).</summary>
    public Dictionary<string, double> Materials { get; set; } = new();
    /// <summary>Goods its finished market trades (TD-076).</summary>
    public List<GoodDefinition> Goods { get; set; } = new();
    /// <summary>Production it brings to the station once built (TD-076).</summary>
    public RecipeDefinition? Recipe { get; set; }
    [JsonIgnore] public StationModuleKind KindType { get; internal set; }
}

/// <summary>All station modules from Data/StationModules/*.json, validated on load.</summary>
public sealed class StationModuleCatalog
{
    /// <summary>The only goods station construction uses (TD-076 economy).</summary>
    public static readonly IReadOnlySet<string> ConstructionGoods = new HashSet<string> { "metal", "electronics" };

    readonly List<StationModuleDefinition> _modules = new();
    readonly Dictionary<string, StationModuleDefinition> _byId = new(StringComparer.Ordinal);

    public IReadOnlyList<StationModuleDefinition> Modules => _modules;
    public int Count => _modules.Count;
    public bool Has(string id) => _byId.ContainsKey(id);
    public StationModuleDefinition Get(string id) => _byId.TryGetValue(id, out var m) ? m : throw new InvalidOperationException($"Unknown station module '{id}'");
    public StationModuleDefinition? Find(string id) => _byId.GetValueOrDefault(id);

    public void AddJson(string json, string source)
    {
        var module = JsonSerializer.Deserialize<StationModuleDefinition>(json, DataJson.Options)
                     ?? throw new InvalidOperationException($"{source}: empty station module");
        Validate(module, source);
        if (!_byId.TryAdd(module.Id, module))
            throw new InvalidOperationException($"{source}: station module '{module.Id}' is defined twice");
        _modules.Add(module);
    }

    /// <summary>Loads every *.json in a directory (engine-free: tests and tools).</summary>
    public static StationModuleCatalog LoadDirectory(string directory)
    {
        var catalog = new StationModuleCatalog();
        foreach (var file in Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            catalog.AddJson(File.ReadAllText(file), Path.GetFileName(file));
        return catalog;
    }

    static void Validate(StationModuleDefinition m, string source)
    {
        if (string.IsNullOrWhiteSpace(m.Id) || string.IsNullOrWhiteSpace(m.Name) || !StationModuleKinds.TryParse(m.Kind, out var kind))
            throw new InvalidOperationException($"{source}: station module needs an id, a name and a known kind");
        if (!(m.BuildSeconds > 0) || !double.IsFinite(m.BuildSeconds))
            throw new InvalidOperationException($"{source}: station module '{m.Id}' needs buildSeconds > 0");
        if (m.KitPrice < 0)
            throw new InvalidOperationException($"{source}: station module '{m.Id}' kitPrice must be >= 0");
        if (m.Materials is null || m.Materials.Count == 0
            || m.Materials.Any(kv => !ConstructionGoods.Contains(kv.Key) || !(kv.Value > 0) || !double.IsFinite(kv.Value)))
            throw new InvalidOperationException($"{source}: station module '{m.Id}' needs positive amounts of known construction goods (metal, electronics)");
        if (m.Goods is null)
            throw new InvalidOperationException($"{source}: station module '{m.Id}' goods must be a list");
        var traded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in m.Goods)
            if (g is null || string.IsNullOrWhiteSpace(g.Commodity) || !traded.Add(g.Commodity)
                || !(g.Target > 0) || !(g.Capacity >= g.Target) || g.Stock < 0 || g.Stock > g.Capacity
                || g.ProductionPerHour < 0 || g.ConsumptionPerHour < 0
                || !double.IsFinite(g.Stock) || !double.IsFinite(g.Target) || !double.IsFinite(g.Capacity)
                || !double.IsFinite(g.ProductionPerHour) || !double.IsFinite(g.ConsumptionPerHour))
                throw new InvalidOperationException($"{source}: station module '{m.Id}' has an invalid good '{g?.Commodity}'");
        if (m.Recipe is { } r)
        {
            if (string.IsNullOrWhiteSpace(r.Id) || !(r.CyclesPerHour > 0) || !double.IsFinite(r.CyclesPerHour)
                || r.Inputs is null || r.Outputs is null || r.Inputs.Count == 0 || r.Outputs.Count == 0
                || r.Inputs.Concat(r.Outputs).Any(kv => !traded.Contains(kv.Key) || !(kv.Value > 0) || !double.IsFinite(kv.Value))
                || r.Inputs.Keys.Intersect(r.Outputs.Keys, StringComparer.Ordinal).Any())
                throw new InvalidOperationException($"{source}: station module '{m.Id}' has an invalid recipe (it must use only goods the module trades)");
        }
        m.KindType = kind;
    }
}
