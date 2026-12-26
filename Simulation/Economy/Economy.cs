using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Economy;

/// <summary>A tradeable good, traded by the tonne.</summary>
public sealed class CommodityDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Price at the market's target stock, credits per tonne.</summary>
    public double BasePrice { get; set; }
    /// <summary>Hold volume one tonne takes (density's inverse, packing included), m³/t.</summary>
    public double VolumePerTonneM3 { get; set; }
}

/// <summary>What a station does with one good: holds stock, makes and uses it over time.</summary>
public sealed class GoodDefinition
{
    public string Commodity { get; set; } = "";
    public double Stock { get; set; }
    /// <summary>Stock at which the price is the base price; less stock, dearer; more, cheaper.</summary>
    public double Target { get; set; }
    public double Capacity { get; set; }
    public double ProductionPerHour { get; set; }
    public double ConsumptionPerHour { get; set; }
}

/// <summary>A production line: per cycle it takes <see cref="Inputs"/> from stock and adds <see cref="Outputs"/>, tonnes.</summary>
public sealed class RecipeDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Dictionary<string, double> Inputs { get; set; } = new();
    public Dictionary<string, double> Outputs { get; set; } = new();
    /// <summary>Cycles per game hour at full rate (the plant's capacity).</summary>
    public double CyclesPerHour { get; set; }
}

public enum RecipeStatus { Running, Starved, Full }

public sealed class MarketDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<GoodDefinition> Goods { get; set; } = new();
    /// <summary>What the station makes from what (TD-076); runs on game time against the market's stock.</summary>
    public List<RecipeDefinition> Recipes { get; set; } = new();
}

/// <summary>Data/Economy/*.json: the commodities and every market in the system.</summary>
public sealed class EconomyData
{
    public List<CommodityDefinition> Commodities { get; set; } = new();
    public List<MarketDefinition> Markets { get; set; } = new();
    /// <summary>Independent traders (each flies a ship the player could fly).</summary>
    public List<TraderDefinition> Traders { get; set; } = new();
    public long TraderCredits { get; set; } = 4000;
    /// <summary>What the player pays for a ship with a captain to trade for them, cr.</summary>
    public long FleetShipPrice { get; set; } = 24000;
    /// <summary>Ships the player can buy to fly themselves, and where (TD-086).</summary>
    public List<ShipOffer> Shipyard { get; set; } = new();
    /// <summary>A hired captain's pay, cr per game hour.</summary>
    public long CaptainWagePerHour { get; set; } = 60;
    /// <summary>Docked services that aren't traded goods: repair, ammunition, missiles, decoys, extinguisher agent (TD-078).</summary>
    public ServicePrices Services { get; set; } = new();
    /// <summary>A station infirmary's bill for treating a pilot recovered after dying in space, cr (TD-066).</summary>
    public long MedicalFee { get; set; } = 1200;
    /// <summary>What the hull insurer keeps when it replaces a lost ship, cr (10% of the hull, TD-066).</summary>
    public long InsuranceDeductible { get; set; } = 2400;
    /// <summary>Turnaround at each station: docking, loading, paperwork, s.</summary>
    public double DockSeconds { get; set; } = 600;
    /// <summary>A pirate ship's own cargo (TD-081).</summary>
    public PirateLootDefinition PirateLoot { get; set; } = new();
    /// <summary>How long an AI wreck stays before salvage crews clear it, s of play nearby; and how many may exist at once (TD-081).</summary>
    public double WreckLifetimeS { get; set; } = 21600;
    public int WreckCap { get; set; } = 12;

    /// <summary>Where pirates hunt: traffic passing within the radius may be raided (chance per pass).</summary>
    public List<RaidZone> RaidZones { get; set; } = new();

    public sealed class RaidZone
    {
        public string Name { get; set; } = "";
        public double[] Center { get; set; } = { 0, 0, 0 };
        public double RadiusM { get; set; }
        public double ChancePerPass { get; set; }

        /// <summary>Does the straight route a→b come within the radius?</summary>
        public bool Covers(Universe.UniversePosition a, Universe.UniversePosition b)
        {
            double abx = b.X - a.X, aby = b.Y - a.Y, abz = b.Z - a.Z;
            double acx = Center[0] - a.X, acy = Center[1] - a.Y, acz = Center[2] - a.Z;
            double len2 = abx * abx + aby * aby + abz * abz;
            double t = len2 > 0 ? Math.Clamp((acx * abx + acy * aby + acz * abz) / len2, 0, 1) : 0;
            double dx = acx - abx * t, dy = acy - aby * t, dz = acz - abz * t;
            return dx * dx + dy * dy + dz * dz <= RadiusM * RadiusM;
        }
    }

    /// <summary>What a pirate ship carries besides the den's stolen goods: a little of these, between the two masses (TD-081).</summary>
    public sealed class PirateLootDefinition
    {
        public List<string> Goods { get; set; } = new();
        public double MinTonnes { get; set; }
        public double MaxTonnes { get; set; }
    }

    public sealed class TraderDefinition
    {
        public string Name { get; set; } = "";
        public string Start { get; set; } = "";
        /// <summary>A hauler's contract goods (TD-087): it only carries these. Empty: anything that pays.</summary>
        public List<string> Goods { get; set; } = new();
    }

    /// <summary>NPC miners (TD-087): each flies a Kestrel out of its home station and mines rocks of one belt field.</summary>
    public List<MinerDefinition> Miners { get; set; } = new();
    public long MinerCredits { get; set; } = 3000;

    public sealed class MinerDefinition
    {
        public string Name { get; set; } = "";
        public string Home { get; set; } = "";
        public string Field { get; set; } = "";
    }

    public static EconomyData FromJson(string json, string source)
    {
        var data = JsonSerializer.Deserialize<EconomyData>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty economy");
        var ids = new HashSet<string>();
        foreach (var c in data.Commodities)
            if (string.IsNullOrWhiteSpace(c.Id) || !ids.Add(c.Id) || !(c.BasePrice > 0) || !(c.VolumePerTonneM3 > 0))
                throw new InvalidOperationException($"{source}: commodity '{c.Id}' needs a unique id, basePrice and volumePerTonneM3 > 0");
        if (data.PirateLoot.Goods.Any(g => !ids.Contains(g)) || !(data.PirateLoot.MinTonnes >= 0) || !(data.PirateLoot.MaxTonnes >= data.PirateLoot.MinTonnes)
            || !(data.WreckLifetimeS > 0) || data.WreckCap < 1)
            throw new InvalidOperationException($"{source}: pirateLoot needs known goods and 0 ≤ minTonnes ≤ maxTonnes; wreckLifetimeS > 0, wreckCap ≥ 1");
        if (!data.Services.Valid) throw new InvalidOperationException($"{source}: service prices must be >= 0");
        if (data.Traders.FirstOrDefault(t => data.Markets.All(m => m.Id != t.Start)) is { } lost)
            throw new InvalidOperationException($"{source}: trader '{lost.Name}' starts at unknown market '{lost.Start}'");
        if (data.Traders.FirstOrDefault(t => t.Goods.Any(g => !ids.Contains(g))) is { } picky)
            throw new InvalidOperationException($"{source}: trader '{picky.Name}' carries an unknown good");
        if (data.Miners.FirstOrDefault(m => string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Field) || data.Markets.All(k => k.Id != m.Home)) is { } miner)
            throw new InvalidOperationException($"{source}: miner '{miner.Name}' needs a name, a field and a known home market");
        if (data.Miners.Select(m => m.Name).Concat(data.Traders.Select(t => t.Name)).GroupBy(n => n).Any(g => g.Count() > 1) || data.MinerCredits < 0)
            throw new InvalidOperationException($"{source}: trader and miner names must be unique; minerCredits >= 0");
        foreach (var m in data.Markets)
            foreach (var g in m.Goods)
                if (!ids.Contains(g.Commodity) || !(g.Target > 0) || !(g.Capacity >= g.Target) || g.Stock < 0 || g.Stock > g.Capacity
                    || g.ProductionPerHour < 0 || g.ConsumptionPerHour < 0)
                    throw new InvalidOperationException($"{source}: market '{m.Id}' good '{g.Commodity}' is invalid (unknown commodity or bad stock numbers)");
        foreach (var m in data.Markets)
            foreach (var r in m.Recipes)
            {
                var traded = m.Goods.Select(g => g.Commodity).ToHashSet();
                if (string.IsNullOrWhiteSpace(r.Id) || !(r.CyclesPerHour > 0) || r.Outputs.Count == 0
                    || r.Inputs.Concat(r.Outputs).Any(kv => !traded.Contains(kv.Key) || !(kv.Value > 0) || !double.IsFinite(kv.Value))
                    || r.Inputs.Keys.Intersect(r.Outputs.Keys).Any())
                    throw new InvalidOperationException($"{source}: market '{m.Id}' recipe '{r.Id}' is invalid (needs an id, cycles > 0, outputs, positive amounts of goods the market trades)");
            }
        return data;
    }

    public CommodityDefinition Commodity(string id) => Commodities.First(c => c.Id == id);

    /// <summary>Chance a straight route a→b gets raided: every pirate zone it crosses gets a try (TD-061).</summary>
    public double RaidChance(Universe.UniversePosition a, Universe.UniversePosition b)
    {
        double safe = 1;
        foreach (var zone in RaidZones)
            if (zone.Covers(a, b)) safe *= 1 - zone.ChancePerPass;
        return 1 - safe;
    }
}

/// <summary>A station market: stock that is produced and consumed over game time, and prices that follow it.</summary>
public sealed class Market
{
    /// <summary>How strongly price answers scarcity: price = base · (target / stock)^k, kept within [0.3, 3] × base.</summary>
    public const double Elasticity = 0.7;
    /// <summary>Half the gap between what the station asks and what it pays.</summary>
    public const double Spread = 0.04;

    readonly EconomyData _data;
    readonly Dictionary<string, double> _stock;
    readonly Dictionary<string, (RecipeStatus Status, double CyclesPerHour)> _recipes = new();
    public MarketDefinition Definition { get; }
    /// <summary>Longest step production integrates at once (a long catch-up runs as many short ones), s.</summary>
    public const double MaxStepS = 60;

    public Market(MarketDefinition definition, EconomyData data)
    {
        Definition = definition;
        _data = data;
        _stock = definition.Goods.ToDictionary(g => g.Commodity, g => g.Stock);
        foreach (var r in definition.Recipes) _recipes[r.Id] = (RecipeStatus.Running, r.CyclesPerHour);
    }

    public IEnumerable<RecipeDefinition> Recipes => Definition.Recipes;
    /// <summary>Whether a recipe ran at full rate last step, or what held it back.</summary>
    public RecipeStatus Status(string recipeId) => _recipes[recipeId].Status;
    /// <summary>Cycles per hour the recipe achieved last step.</summary>
    public double ActualCyclesPerHour(string recipeId) => _recipes[recipeId].CyclesPerHour;

    public IEnumerable<GoodDefinition> Goods => Definition.Goods;
    public double Stock(string id) => _stock.TryGetValue(id, out var s) ? s : 0;
    GoodDefinition Good(string id) => Definition.Goods.First(g => g.Commodity == id);
    public bool Trades(string id) => _stock.ContainsKey(id);

    public double MidPrice(string id) => MidPriceAt(id, Stock(id));

    double MidPriceAt(string id, double stock)
    {
        var good = Good(id);
        double factor = Math.Pow(good.Target / Math.Max(stock, 1), Elasticity);
        return _data.Commodity(id).BasePrice * Math.Clamp(factor, 0.3, 3.0);
    }

    /// <summary>Mean mid price while the stock goes from <paramref name="from"/> to <paramref name="to"/> (Simpson's rule, 16 slices).</summary>
    double MeanMid(string id, double from, double to)
    {
        if (Math.Abs(to - from) < 1e-9) return MidPriceAt(id, from);
        const int n = 16;
        double h = (to - from) / n, sum = MidPriceAt(id, from) + MidPriceAt(id, to);
        for (int i = 1; i < n; i++) sum += MidPriceAt(id, from + i * h) * (i % 2 == 1 ? 4 : 2);
        return sum * h / 3 / (to - from);
    }

    /// <summary>
    /// What buying this much costs: each tonne at the price the stock has when it is taken (slippage, TD-087). Charging a whole
    /// lot at the price before the trade let a full hold of a scarce good pump money between two stations.
    /// </summary>
    public long BuyCost(string id, double tonnes) => (long)Math.Ceiling(MeanMid(id, Stock(id), Stock(id) - tonnes) * (1 + Spread) * tonnes);
    /// <summary>What selling this much pays, each tonne at the price the stock has when it is added.</summary>
    public long SellRevenue(string id, double tonnes) => (long)Math.Floor(MeanMid(id, Stock(id), Stock(id) + tonnes) * (1 - Spread) * tonnes);

    /// <summary>What the station charges per tonne.</summary>
    public long AskPrice(string id) => (long)Math.Ceiling(MidPrice(id) * (1 + Spread));
    /// <summary>What the station pays per tonne.</summary>
    public long BidPrice(string id) => (long)Math.Floor(MidPrice(id) * (1 - Spread));

    /// <summary>Production and consumption over game time (runs whether or not anyone is watching).</summary>
    public void Tick(double seconds)
    {
        if (!(seconds > 0) || !double.IsFinite(seconds)) return;
        while (seconds > 0)
        {
            double dt = Math.Min(seconds, MaxStepS);
            seconds -= dt;
            foreach (var g in Definition.Goods)
                _stock[g.Commodity] = Math.Clamp(_stock[g.Commodity] + (g.ProductionPerHour - g.ConsumptionPerHour) * dt / 3600, 0, g.Capacity);
            foreach (var r in Definition.Recipes) Produce(r, dt);
        }
    }

    /// <summary>Runs a recipe for <paramref name="dt"/>: as many cycles as its rate, its inputs in stock and room for its outputs allow.</summary>
    void Produce(RecipeDefinition r, double dt)
    {
        double want = r.CyclesPerHour * dt / 3600, cycles = want;
        var status = RecipeStatus.Running;
        foreach (var (id, amount) in r.Inputs)
            if (Stock(id) / amount < cycles) { cycles = Stock(id) / amount; status = RecipeStatus.Starved; }
        foreach (var (id, amount) in r.Outputs)
            if (Room(id) / amount < cycles) { cycles = Room(id) / amount; status = RecipeStatus.Full; }
        cycles = Math.Max(0, cycles);
        foreach (var (id, amount) in r.Inputs) _stock[id] = Math.Max(0, _stock[id] - cycles * amount);
        foreach (var (id, amount) in r.Outputs) _stock[id] = Math.Min(Good(id).Capacity, _stock[id] + cycles * amount);
        _recipes[r.Id] = (cycles >= want * 0.999 ? RecipeStatus.Running : status, cycles / dt * 3600);
    }

    internal void SetStock(string id, double tonnes)
    {
        if (_stock.ContainsKey(id)) _stock[id] = Math.Clamp(tonnes, 0, Good(id).Capacity);
    }

    internal void Change(string id, double tonnes) => _stock[id] = Math.Clamp(_stock[id] + tonnes, 0, Good(id).Capacity);
    internal double Room(string id) => Good(id).Capacity - Stock(id);
}

/// <summary>The player's money, whole credits.</summary>
/// <summary>A ship a station's yard sells (TD-086): the player takes it over on the pad; the ship they came in joins their fleet with a hired captain.</summary>
public sealed class ShipOffer
{
    /// <summary>Ship definition id (Data/Ships).</summary>
    public string Ship { get; set; } = "";
    public string Name { get; set; } = "";
    public long Price { get; set; }
    /// <summary>Market ids of the stations whose yard sells it.</summary>
    public List<string> Stations { get; set; } = new();
}

public static class Shipyard
{
    /// <summary>This station's offer of that ship, if its yard sells it.</summary>
    public static ShipOffer? OfferAt(EconomyData data, string marketId, string shipId) =>
        data.Shipyard.FirstOrDefault(o => o.Ship == shipId && o.Stations.Contains(marketId));

    /// <summary>Pays for the ship at this station. False (nothing charged) if the yard doesn't sell it there or the account can't cover it.</summary>
    public static bool Buy(Account account, ShipOffer offer, string marketId)
    {
        if (!offer.Stations.Contains(marketId) || offer.Price <= 0 || account.Credits < offer.Price) return false;
        account.Credits -= offer.Price;
        return true;
    }

    /// <summary>"Your Petrel 2" for a "Petrel GS-1": the model's name without its type number, with the first free number (saves match traders by name).</summary>
    public static string FleetName(string model, IEnumerable<string> taken)
    {
        string name = model.Split(' ').FirstOrDefault(w => w.Length > 0 && w.All(char.IsLetter)) ?? model;
        int n = 1;
        while (taken.Contains($"Your {name} {n}")) n++;
        return $"Your {name} {n}";
    }
}

public sealed class Account
{
    public long Credits { get; internal set; }
    public Account(long credits) => Credits = credits;
}

public enum TradeResult { Ok, UnknownGood, NotEnoughStock, NotEnoughCredits, NotEnoughSpace, NotInHold, StationFull, BadAmount }

/// <summary>Buying and selling whole tonnes between a market, a ship's hold and an account. Nothing changes unless all checks pass.</summary>
public static class Trade
{
    public static TradeResult Buy(Market market, CargoHold hold, Account account, CommodityDefinition good, double tonnes)
    {
        if (!(tonnes > 0) || !double.IsFinite(tonnes)) return TradeResult.BadAmount;
        if (!market.Trades(good.Id)) return TradeResult.UnknownGood;
        if (market.Stock(good.Id) < tonnes) return TradeResult.NotEnoughStock;
        long cost = market.BuyCost(good.Id, tonnes);
        if (account.Credits < cost) return TradeResult.NotEnoughCredits;
        if (hold.FreeM3 < tonnes * good.VolumePerTonneM3 - 1e-9) return TradeResult.NotEnoughSpace;
        account.Credits -= cost;
        market.Change(good.Id, -tonnes);
        hold.Add(good, tonnes);
        return TradeResult.Ok;
    }

    public static TradeResult Sell(Market market, CargoHold hold, Account account, CommodityDefinition good, double tonnes)
    {
        if (!(tonnes > 0) || !double.IsFinite(tonnes)) return TradeResult.BadAmount;
        if (!market.Trades(good.Id)) return TradeResult.UnknownGood;
        if (hold.Tonnes(good.Id) < tonnes - 1e-9) return TradeResult.NotInHold;
        if (market.Room(good.Id) < tonnes) return TradeResult.StationFull;
        account.Credits += market.SellRevenue(good.Id, tonnes);
        market.Change(good.Id, tonnes);
        hold.Remove(good, tonnes);
        return TradeResult.Ok;
    }
}
