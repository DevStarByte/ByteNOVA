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

public sealed class MarketDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<GoodDefinition> Goods { get; set; } = new();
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
    /// <summary>A hired captain's pay, cr per game hour.</summary>
    public long CaptainWagePerHour { get; set; } = 60;
    /// <summary>A station infirmary's bill for treating a pilot recovered after dying in space, cr (TD-066).</summary>
    public long MedicalFee { get; set; } = 1200;
    /// <summary>What the hull insurer keeps when it replaces a lost ship, cr (10% of the hull, TD-066).</summary>
    public long InsuranceDeductible { get; set; } = 2400;
    /// <summary>Turnaround at each station: docking, loading, paperwork, s.</summary>
    public double DockSeconds { get; set; } = 600;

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

    public sealed class TraderDefinition
    {
        public string Name { get; set; } = "";
        public string Start { get; set; } = "";
    }

    public static EconomyData FromJson(string json, string source)
    {
        var data = JsonSerializer.Deserialize<EconomyData>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty economy");
        var ids = new HashSet<string>();
        foreach (var c in data.Commodities)
            if (string.IsNullOrWhiteSpace(c.Id) || !ids.Add(c.Id) || !(c.BasePrice > 0) || !(c.VolumePerTonneM3 > 0))
                throw new InvalidOperationException($"{source}: commodity '{c.Id}' needs a unique id, basePrice and volumePerTonneM3 > 0");
        if (data.Traders.FirstOrDefault(t => data.Markets.All(m => m.Id != t.Start)) is { } lost)
            throw new InvalidOperationException($"{source}: trader '{lost.Name}' starts at unknown market '{lost.Start}'");
        foreach (var m in data.Markets)
            foreach (var g in m.Goods)
                if (!ids.Contains(g.Commodity) || !(g.Target > 0) || !(g.Capacity >= g.Target) || g.Stock < 0 || g.Stock > g.Capacity
                    || g.ProductionPerHour < 0 || g.ConsumptionPerHour < 0)
                    throw new InvalidOperationException($"{source}: market '{m.Id}' good '{g.Commodity}' is invalid (unknown commodity or bad stock numbers)");
        return data;
    }

    public CommodityDefinition Commodity(string id) => Commodities.First(c => c.Id == id);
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
    public MarketDefinition Definition { get; }

    public Market(MarketDefinition definition, EconomyData data)
    {
        Definition = definition;
        _data = data;
        _stock = definition.Goods.ToDictionary(g => g.Commodity, g => g.Stock);
    }

    public IEnumerable<GoodDefinition> Goods => Definition.Goods;
    public double Stock(string id) => _stock.TryGetValue(id, out var s) ? s : 0;
    GoodDefinition Good(string id) => Definition.Goods.First(g => g.Commodity == id);
    public bool Trades(string id) => _stock.ContainsKey(id);

    public double MidPrice(string id)
    {
        var good = Good(id);
        double factor = Math.Pow(good.Target / Math.Max(Stock(id), 1), Elasticity);
        return _data.Commodity(id).BasePrice * Math.Clamp(factor, 0.3, 3.0);
    }

    /// <summary>What the station charges per tonne.</summary>
    public long AskPrice(string id) => (long)Math.Ceiling(MidPrice(id) * (1 + Spread));
    /// <summary>What the station pays per tonne.</summary>
    public long BidPrice(string id) => (long)Math.Floor(MidPrice(id) * (1 - Spread));

    /// <summary>Production and consumption over game time (runs whether or not anyone is watching).</summary>
    public void Tick(double seconds)
    {
        if (!(seconds > 0) || !double.IsFinite(seconds)) return;
        foreach (var g in Definition.Goods)
            _stock[g.Commodity] = Math.Clamp(_stock[g.Commodity] + (g.ProductionPerHour - g.ConsumptionPerHour) * seconds / 3600, 0, g.Capacity);
    }

    internal void SetStock(string id, double tonnes)
    {
        if (_stock.ContainsKey(id)) _stock[id] = Math.Clamp(tonnes, 0, Good(id).Capacity);
    }

    internal void Change(string id, double tonnes) => _stock[id] = Math.Clamp(_stock[id] + tonnes, 0, Good(id).Capacity);
    internal double Room(string id) => Good(id).Capacity - Stock(id);
}

/// <summary>The player's money, whole credits.</summary>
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
        long cost = (long)Math.Ceiling(market.AskPrice(good.Id) * tonnes);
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
        account.Credits += (long)Math.Floor(market.BidPrice(good.Id) * tonnes);
        market.Change(good.Id, tonnes);
        hold.Remove(good, tonnes);
        return TradeResult.Ok;
    }
}
