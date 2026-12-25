using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Universe;

namespace ByteNOVA.Simulation.Stations;

public enum StationBuildPhase { AwaitingMaterials, Building, Built }

/// <summary>One module placed at a station: waiting for materials, building on game time, or built.</summary>
public sealed class StationModuleState
{
    public string ModuleId { get; set; } = "";
    public StationBuildPhase Phase { get; set; }
    public double RemainingS { get; set; }
}

/// <summary>
/// A player-built station (TD-100): its chosen circular orbit around a system body (TD-046/049), its modules, and the
/// market it trades. Positions follow Kepler's third law like OrbitalAnchor.
/// </summary>
public sealed class StationSite
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string MarketId { get; set; } = "";
    public string BodyId { get; set; } = "";
    public double OrbitRadiusM { get; set; }
    /// <summary>Angle of the station on its orbit at game time t = 0, rad.</summary>
    public double PhaseRad { get; set; }
    public List<StationModuleState> Modules { get; set; } = new();

    public bool HasModule(string id) => Modules.Any(m => m.ModuleId == id);
    public StationModuleState? FindModule(string id) => Modules.FirstOrDefault(m => m.ModuleId == id);
    public bool IsBuilt(string id) => FindModule(id)?.Phase == StationBuildPhase.Built;
    public bool CoreBuilt => IsBuilt("core");

    /// <summary>Orbital period around its body, s.</summary>
    public double OrbitPeriodS(StarSystem system) =>
        2 * Math.PI * Math.Sqrt(OrbitRadiusM * OrbitRadiusM * OrbitRadiusM
                               / (StarSystem.GravitationalConstant * system.Body(BodyId)!.MassKg));

    /// <summary>Universe position on the circular orbit at game time <paramref name="timeS"/>.</summary>
    public UniversePosition OrbitPosition(StarSystem system, double timeS)
    {
        double angle = PhaseRad + 2 * Math.PI * timeS / OrbitPeriodS(system);
        var center = system.PositionOf(BodyId, timeS);
        return center + new UniversePosition(OrbitRadiusM * Math.Cos(angle), 0, OrbitRadiusM * Math.Sin(angle));
    }

    /// <summary>Orbital speed around the body, m/s.</summary>
    public double OrbitSpeed(StarSystem system) => 2 * Math.PI * OrbitRadiusM / OrbitPeriodS(system);
}

/// <summary>
/// Engine-free player station program (TD-100): buy construction kits, pick an orbit, place the core from the cockpit,
/// deliver metal and electronics (or let haulers sell them to the site market), and modules build over game time.
/// </summary>
public sealed class StationProgram
{
    /// <summary>Lowest circular orbit a station may take above a body's surface, m.</summary>
    public const double MinAltitudeM = 150_000;
    /// <summary>Highest orbit allowed: inside this fraction of the body's sphere of influence (TD-049).</summary>
    public const double MaxSoiFraction = 0.45;
    /// <summary>The ship must be this close to the chosen orbit radius to place the core, m.</summary>
    public const double OrbitToleranceM = 5_000;
    /// <summary>The ship must be this close to the ecliptic plane (where OrbitalAnchor orbits), m.</summary>
    public const double PlaneToleranceM = 5_000;

    public List<StationSite> Sites { get; } = new();
    public Dictionary<string, int> Kits { get; } = new(StringComparer.Ordinal);
    public string? PlannedBodyId { get; private set; }
    public double PlannedAltitudeM { get; private set; }
    public bool HasPlan => PlannedBodyId != null;
    public bool HasStation => Sites.Count > 0;

    public int KitsOf(string moduleId) => Kits.TryGetValue(moduleId, out var n) ? n : 0;
    public StationSite? SiteByMarket(string marketId) => Sites.FirstOrDefault(s => s.MarketId == marketId);

    /// <summary>Orbit choices the terminal offers: each system body at two altitudes (TD-046).</summary>
    public static IReadOnlyList<(string BodyId, double AltitudeM)> OrbitPresets(StarSystem system)
    {
        var list = new List<(string, double)>();
        foreach (var body in system.Bodies)
        {
            list.Add((body.Id, 200_000));
            list.Add((body.Id, 600_000));
        }
        return list;
    }

    /// <summary>Buys one construction kit for a module at a station terminal. Nothing charged if unaffordable or unknown.</summary>
    public bool BuyKit(string moduleId, StationModuleCatalog catalog, Account account)
    {
        if (catalog.Find(moduleId) is not { } def || def.KitPrice <= 0 || account.Credits < def.KitPrice) return false;
        account.Credits -= def.KitPrice;
        Kits[moduleId] = KitsOf(moduleId) + 1;
        return true;
    }

    /// <summary>Picks a real circular orbit around a body of the system (TD-046/049).</summary>
    public bool ChooseOrbit(StarSystem system, string bodyId, double altitudeM, out string error)
    {
        error = "";
        if (system.Bodies.FirstOrDefault(b => b.Id == bodyId) is not { } body)
        {
            error = $"There is no body called '{bodyId}' here.";
            return false;
        }
        if (!double.IsFinite(altitudeM) || altitudeM < MinAltitudeM)
        {
            error = $"The orbit must be at least {MinAltitudeM / 1000:0} km above {body.Name}.";
            return false;
        }
        double radius = body.RadiusM + altitudeM;
        if (radius > MaxSoiFraction * system.SphereOfInfluenceM(body))
        {
            error = $"That orbit is too far from {body.Name} to hold a station.";
            return false;
        }
        PlannedBodyId = bodyId;
        PlannedAltitudeM = altitudeM;
        return true;
    }

    /// <summary>
    /// Places the station core on the planned orbit when the ship is on it. Consumes the core kit and creates the site
    /// (its market is registered by the world layer). Null with a message if the kit, orbit or ship position is wrong.
    /// </summary>
    public StationSite? PlaceCore(StarSystem system, double timeS, UniversePosition shipPos, out string error)
    {
        error = "";
        if (Sites.Count > 0)
        {
            error = "You already operate a station.";
            return null;
        }
        if (!HasPlan || PlannedBodyId is not { } bodyId)
        {
            error = "Pick an orbit at a station terminal first.";
            return null;
        }
        if (KitsOf("core") <= 0)
        {
            error = "Buy a construction kit at a station terminal first.";
            return null;
        }
        var body = system.Body(bodyId)!;
        double r = body.RadiusM + PlannedAltitudeM;
        var center = system.PositionOf(bodyId, timeS);
        double dx = shipPos.X - center.X, dy = shipPos.Y - center.Y, dz = shipPos.Z - center.Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        if (Math.Abs(dist - r) > OrbitToleranceM || Math.Abs(dy) > PlaneToleranceM)
        {
            error = $"Fly to the chosen orbit first: {PlannedAltitudeM / 1000:0} km above {body.Name}.";
            return null;
        }
        double period = 2 * Math.PI * Math.Sqrt(r * r * r / (StarSystem.GravitationalConstant * body.MassKg));
        double phase = Math.Atan2(dz, dx) - 2 * Math.PI * timeS / period;
        phase = Math.Atan2(Math.Sin(phase), Math.Cos(phase)); // keep in [-pi, pi]
        Kits["core"] = KitsOf("core") - 1;
        if (Kits["core"] <= 0) Kits.Remove("core");
        int n = Sites.Count + 1;
        var site = new StationSite
        {
            Id = $"player_station_{n}", Name = $"Your Station {n}", MarketId = $"player_station_{n}",
            BodyId = bodyId, OrbitRadiusM = r, PhaseRad = phase,
        };
        site.Modules.Add(new StationModuleState { ModuleId = "core", Phase = StationBuildPhase.AwaitingMaterials });
        Sites.Add(site);
        return site;
    }

    /// <summary>Places a module order at an existing site (core must be built for every other module; each module once).</summary>
    public StationModuleState? PlaceModule(StationSite site, string moduleId, StationModuleCatalog catalog)
    {
        if (!catalog.Has(moduleId) || site.HasModule(moduleId)) return null;
        if (moduleId != "core" && !site.CoreBuilt) return null;
        var state = new StationModuleState { ModuleId = moduleId, Phase = StationBuildPhase.AwaitingMaterials };
        site.Modules.Add(state);
        return state;
    }

    /// <summary>At the station's own terminal: buys a kit if one isn't held and orders the selected module.</summary>
    public bool BuyAndPlace(StationSite site, string moduleId, Account account, StationModuleCatalog catalog, out string message)
    {
        if (catalog.Find(moduleId) is not { } def) { message = "Unknown module."; return false; }
        if (site.HasModule(moduleId)) { message = $"{def.Name} is already at this station."; return false; }
        if (moduleId != "core" && !site.CoreBuilt) { message = "Finish the station core first."; return false; }
        if (KitsOf(moduleId) == 0 && !BuyKit(moduleId, catalog, account))
        {
            message = $"A {def.Name.ToLowerInvariant()} kit costs {def.KitPrice:N0} cr.";
            return false;
        }
        Kits[moduleId] = KitsOf(moduleId) - 1;
        if (Kits[moduleId] <= 0) Kits.Remove(moduleId);
        PlaceModule(site, moduleId, catalog);
        message = $"{def.Name} ordered: deliver {DescribeMaterials(def)} to build it.";
        return true;
    }

    public static string DescribeMaterials(StationModuleDefinition def) =>
        string.Join(" and ", def.Materials.Select(kv => $"{kv.Value:0.#} t {kv.Key}"));

    /// <summary>Moves materials from the ship's hold into the site's construction stock (its market).</summary>
    public double Deliver(StationSite site, Market market, CargoHold hold, EconomyData data, string commodity, double tonnes)
    {
        if (commodity is not ("metal" or "electronics") || !market.Trades(commodity)) return 0;
        double take = Math.Min(hold.Tonnes(commodity), tonnes);
        if (!(take > 0)) return 0;
        hold.Remove(data.Commodity(commodity), take);
        market.Change(commodity, take);
        return take;
    }

    public (double Metal, double Electronics) DeliverAllFromHold(StationSite site, Market market, CargoHold hold, EconomyData data) =>
        (Deliver(site, market, hold, data, "metal", double.PositiveInfinity),
         Deliver(site, market, hold, data, "electronics", double.PositiveInfinity));

    /// <summary>
    /// Runs construction on game time (steps of at most 60 s so a long catch-up equals many short ticks):
    /// a placed module starts once the site market holds all its materials (they are consumed), then finishes after
    /// its build seconds. Finished modules are appended to <paramref name="finished"/>.
    /// </summary>
    public void Tick(EconomyData data, StationModuleCatalog catalog, IReadOnlyDictionary<string, Market> markets, double dt,
                     List<(StationSite Site, string ModuleId)> finished)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        double remaining = dt;
        while (remaining > 0)
        {
            double step = Math.Min(remaining, 60);
            remaining -= step;
            foreach (var site in Sites)
            {
                if (!markets.TryGetValue(site.MarketId, out var market)) continue;
                foreach (var m in site.Modules)
                {
                    if (m.Phase != StationBuildPhase.AwaitingMaterials) continue;
                    if (catalog.Find(m.ModuleId) is not { } def) continue;
                    if (!def.Materials.All(kv => market.Trades(kv.Key) && market.Stock(kv.Key) + 1e-9 >= kv.Value)) continue;
                    foreach (var (id, amount) in def.Materials) market.Change(id, -amount);
                    m.Phase = StationBuildPhase.Building;
                    m.RemainingS = def.BuildSeconds;
                }
                foreach (var m in site.Modules)
                {
                    if (m.Phase != StationBuildPhase.Building) continue;
                    m.RemainingS -= step;
                    if (m.RemainingS > 0) continue;
                    m.RemainingS = 0;
                    m.Phase = StationBuildPhase.Built;
                    finished.Add((site, m.ModuleId));
                }
            }
        }
    }

    /// <summary>
    /// The market a site trades right now (TD-076): it always buys metal and electronics for construction, and gains
    /// the goods and recipes of every module that is built.
    /// </summary>
    public MarketDefinition BuildMarketDefinition(StationSite site, StationModuleCatalog catalog)
    {
        var def = new MarketDefinition { Id = site.MarketId, Name = site.Name };
        AddGood(def, "metal", 0, 60, 400, 0, 0);
        AddGood(def, "electronics", 0, 25, 120, 0, 0);
        foreach (var m in site.Modules.Where(m => m.Phase == StationBuildPhase.Built))
        {
            var md = catalog.Get(m.ModuleId);
            foreach (var g in md.Goods)
                AddGood(def, g.Commodity, g.Stock, g.Target, g.Capacity, g.ProductionPerHour, g.ConsumptionPerHour);
            if (md.Recipe is { } r && def.Recipes.All(x => x.Id != r.Id))
                def.Recipes.Add(new RecipeDefinition { Id = r.Id, Name = r.Name, Inputs = new(r.Inputs), Outputs = new(r.Outputs), CyclesPerHour = r.CyclesPerHour });
        }
        return def;
    }

    static void AddGood(MarketDefinition def, string commodity, double stock, double target, double capacity, double production, double consumption)
    {
        var existing = def.Goods.FirstOrDefault(g => g.Commodity == commodity);
        if (existing == null)
        {
            def.Goods.Add(new GoodDefinition
            {
                Commodity = commodity, Stock = stock, Target = target, Capacity = capacity,
                ProductionPerHour = production, ConsumptionPerHour = consumption,
            });
            return;
        }
        double newCapacity = existing.Capacity + capacity;
        existing.Capacity = newCapacity;
        existing.Target += target;
        existing.Stock = Math.Clamp(existing.Stock + stock, 0, newCapacity);
        existing.ProductionPerHour += production;
        existing.ConsumptionPerHour += consumption;
    }

    // Saves (optional world save field, TD-100)

    public StationProgramSave? Capture()
    {
        if (Sites.Count == 0 && Kits.Values.All(v => v <= 0) && PlannedBodyId == null) return null;
        return new StationProgramSave
        {
            Sites = Sites.Select(s => new StationSiteSave
            {
                Id = s.Id, Name = s.Name, MarketId = s.MarketId, BodyId = s.BodyId,
                OrbitRadiusM = s.OrbitRadiusM, PhaseRad = s.PhaseRad,
                Modules = s.Modules.Select(m => new StationModuleSave { ModuleId = m.ModuleId, Phase = m.Phase, RemainingS = m.RemainingS }).ToList(),
            }).ToList(),
            Kits = Kits.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value),
            PlannedBodyId = PlannedBodyId,
            PlannedAltitudeM = PlannedAltitudeM,
        };
    }

    public void Restore(StationProgramSave? save, StationModuleCatalog catalog)
    {
        Sites.Clear();
        Kits.Clear();
        PlannedBodyId = null;
        PlannedAltitudeM = 0;
        if (save == null) return;
        if (!string.IsNullOrWhiteSpace(save.PlannedBodyId))
        {
            PlannedBodyId = save.PlannedBodyId;
            PlannedAltitudeM = save.PlannedAltitudeM;
        }
        foreach (var (id, count) in save.Kits)
        {
            catalog.Get(id);
            if (count > 0) Kits[id] = count;
        }
        foreach (var s in save.Sites)
        {
            var site = new StationSite
            {
                Id = s.Id, Name = s.Name, MarketId = s.MarketId, BodyId = s.BodyId,
                OrbitRadiusM = s.OrbitRadiusM, PhaseRad = s.PhaseRad,
            };
            foreach (var m in s.Modules)
            {
                catalog.Get(m.ModuleId);
                site.Modules.Add(new StationModuleState { ModuleId = m.ModuleId, Phase = m.Phase, RemainingS = m.RemainingS });
            }
            Sites.Add(site);
        }
    }
}

public sealed class StationProgramSave
{
    public List<StationSiteSave> Sites { get; set; } = new();
    public Dictionary<string, int> Kits { get; set; } = new();
    public string? PlannedBodyId { get; set; }
    public double PlannedAltitudeM { get; set; }
}

public sealed class StationSiteSave
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string MarketId { get; set; } = "";
    public string BodyId { get; set; } = "";
    public double OrbitRadiusM { get; set; }
    public double PhaseRad { get; set; }
    public List<StationModuleSave> Modules { get; set; } = new();
}

public sealed class StationModuleSave
{
    public string ModuleId { get; set; } = "";
    public StationBuildPhase Phase { get; set; }
    public double RemainingS { get; set; }
}
