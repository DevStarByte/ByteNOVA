using System;
using System.Collections.Generic;
using System.Linq;

namespace ByteNOVA.Simulation.Economy;

/// <summary>
/// An independent trader, simulated abstractly on game time (wherever the player is): docked, it sells what it carries,
/// waits out its turnaround, then buys the cargo with the best profit per trip to another market and flies there.
/// Its trades go through the same markets and rules as the player's, so it moves real stock and keeps prices alive.
/// </summary>
public sealed class Trader
{
    public enum TraderState { Docked, Travelling }

    /// <summary>Don't fly for less than this margin over the purchase price.</summary>
    public const double MinMargin = 0.05;
    /// <summary>Wait before re-planning when nothing pays.</summary>
    public const double IdleRetryS = 1800;

    /// <summary>Ship definition id of a trader whose ship isn't recorded: the independents, and saves from before the fleet kept its models.</summary>
    public const string DefaultModel = "kestrel_mk1";

    public string Name { get; }
    /// <summary>Definition id of the ship it flies.</summary>
    public string Model { get; init; } = DefaultModel;
    public CargoHold Hold { get; }
    public Account Account { get; }
    public double DockSeconds { get; }
    public TraderState State { get; private set; } = TraderState.Docked;
    /// <summary>Market docked at, or the one departed from while travelling.</summary>
    public string Location { get; private set; }
    public string? Destination { get; private set; }
    public string? Carrying { get; private set; }
    public double SecondsLeft { get; private set; }
    /// <summary>This trip will be (or was) raided: the cargo never arrives.</summary>
    public bool RaidPending { get; private set; }
    public int TimesRaided { get; private set; }
    /// <summary>What the last raid took (the pirates have it now).</summary>
    public Dictionary<string, double> Stolen { get; private set; } = new();
    /// <summary>Market and game-trip of the last raid's destination (for station screens), or null.</summary>
    public string? LastRaidedRoute { get; private set; }
    readonly Random _rng;

    /// <summary>Flies for the player, trading with the player's account.</summary>
    public bool PlayerOwned { get; }
    /// <summary>A hauler only carries these (TD-087); null: anything that pays.</summary>
    public IReadOnlySet<string>? Goods { get; init; }

    public Trader(string name, string location, double holdM3, long credits, double dockSeconds)
        : this(name, location, holdM3, new Account(credits), dockSeconds, playerOwned: false) { }

    /// <param name="account">Whose money it trades with (the player's, for a player-owned trader).</param>
    public Trader(string name, string location, double holdM3, Account account, double dockSeconds, bool playerOwned)
    {
        Name = name;
        Location = location;
        Hold = new CargoHold(holdM3);
        Account = account;
        PlayerOwned = playerOwned;
        DockSeconds = dockSeconds;
        SecondsLeft = dockSeconds;
        _rng = new Random(StableHash(name)); // deterministic per trader: same world, same fate
    }

    /// <summary>The raid on this trip was beaten off: the cargo will arrive.</summary>
    public void CancelRaid() => RaidPending = false;

    /// <summary>An ordered fleet ship (TD-097) docked at a market: the fleet agent moves it there.</summary>
    public void SyncFleetLocation(string marketId)
    {
        Location = marketId;
        Destination = null;
        State = TraderState.Docked;
    }

    internal void Restore(TraderState state, string location, string? destination, string? carrying, double secondsLeft, long credits, bool raidPending = false)
    {
        RaidPending = raidPending;
        State = state;
        Location = location;
        Destination = destination;
        Carrying = carrying;
        SecondsLeft = secondsLeft;
        Account.Credits = credits;
    }

    /// <param name="tripSeconds">Flight time between two markets right now.</param>
    /// <param name="raidChance">Chance this route gets raided (pirate zones it crosses); null = safe.</param>
    /// <param name="raided">Decides whether this departure gets raided (TD-091: an encounter in the faction world); null: roll <paramref name="raidChance"/>.</param>
    public void Tick(double dt, IReadOnlyDictionary<string, Market> markets, EconomyData data, Func<string, string, double> tripSeconds,
                     Func<string, string, double>? raidChance = null, Func<string, string, bool>? raided = null)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        SecondsLeft -= dt;
        if (SecondsLeft > 0) return;
        if (State == TraderState.Travelling)
        {
            string from = Location;
            Location = Destination!;
            Destination = null;
            State = TraderState.Docked;
            if (RaidPending)
            {
                // Boarded on the way: the cargo is gone, the ship and crew let go.
                Stolen = Hold.Goods.ToDictionary(id => id, Hold.Tonnes);
                foreach (var id in Hold.Goods.ToList()) Hold.Remove(data.Commodity(id), Hold.Tonnes(id));
                RaidPending = false;
                TimesRaided++;
                LastRaidedRoute = $"{from}>{Location}";
            }
            SellAll(markets[Location], data);
            SecondsLeft = DockSeconds;
            return;
        }
        if (Plan(markets, data, raidChance) is { } plan && Trade.Buy(markets[Location], Hold, Account, plan.Good, plan.Tonnes) == TradeResult.Ok)
        {
            Carrying = plan.Good.Id;
            Destination = plan.To;
            RaidPending = raided != null ? raided(Location, plan.To) : raidChance != null && _rng.NextDouble() < raidChance(Location, plan.To);
            State = TraderState.Travelling;
            SecondsLeft = Math.Max(1, tripSeconds(Location, plan.To));
        }
        else if (Reposition(markets, data, raidChance) is { } elsewhere)
        {
            // Nothing worth carrying from here: fly on empty to where the next good cargo is (pirates take nothing from an empty hold).
            Carrying = null;
            Destination = elsewhere;
            RaidPending = false;
            State = TraderState.Travelling;
            SecondsLeft = Math.Max(1, tripSeconds(Location, elsewhere));
        }
        else SecondsLeft = IdleRetryS;
    }

    void SellAll(Market market, EconomyData data)
    {
        foreach (var id in Hold.Goods.ToList())
        {
            double tonnes = Math.Floor(Math.Min(Hold.Tonnes(id), market.Trades(id) ? RoomAt(market, id) : 0));
            if (tonnes > 0) Trade.Sell(market, Hold, Account, data.Commodity(id), tonnes);
        }
        Carrying = Hold.Goods.FirstOrDefault();
    }

    static int StableHash(string s)
    {
        unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h; }
    }

    static double RoomAt(Market market, string id) => Math.Floor(market.Goods.First(g => g.Commodity == id).Capacity - market.Stock(id));

    /// <summary>The other market with the best cargo to fly from (as if docked there now), if any pays.</summary>
    string? Reposition(IReadOnlyDictionary<string, Market> markets, EconomyData data, Func<string, string, double>? risk)
    {
        string here = Location, best = "";
        double bestProfit = 0;
        foreach (var id in markets.Keys.Where(k => k != here).OrderBy(k => k, StringComparer.Ordinal))
        {
            Location = id;
            if (Plan(markets, data, risk) is { } plan && plan.Profit > bestProfit) (best, bestProfit) = (id, plan.Profit);
        }
        Location = here;
        return bestProfit > 0 ? best : null;
    }

    /// <summary>
    /// Best whole-tonne cargo from here to another market by total profit, or null if nothing clears the margin. A hauler
    /// prefers its contract goods and takes any paying backhaul when none of them pays from here (it doesn't sit idle).
    /// </summary>
    (CommodityDefinition Good, double Tonnes, string To, double Profit)? Plan(IReadOnlyDictionary<string, Market> markets, EconomyData data, Func<string, string, double>? risk) =>
        Plan(markets, data, Goods, risk) ?? (Goods != null ? Plan(markets, data, null, risk) : null);

    /// <remarks>Weighs the raid risk on each route (TD-091): a lot is worth its revenue times the odds it arrives, less its cost,
    /// so a trader doesn't stake everything on a run through pirate space for a thin margin.</remarks>
    (CommodityDefinition Good, double Tonnes, string To, double Profit)? Plan(IReadOnlyDictionary<string, Market> markets, EconomyData data, IReadOnlySet<string>? only,
                                                                              Func<string, string, double>? risk)
    {
        var here = markets[Location];
        (CommodityDefinition Good, double Tonnes, string To, double Profit)? best = null;
        double bestProfit = 0;
        foreach (var g in here.Goods)
        {
            if (only != null && !only.Contains(g.Commodity)) continue;
            var good = data.Commodity(g.Commodity);
            long ask = here.AskPrice(good.Id);
            foreach (var (id, there) in markets)
            {
                if (id == Location || !there.Trades(good.Id)) continue;
                long bid = there.BidPrice(good.Id);
                if (bid < ask * (1 + MinMargin)) continue;
                double danger = Math.Clamp(risk?.Invoke(Location, id) ?? 0, 0, 1);
                double stake = Account.Credits * Math.Max(0, 1 - 2 * danger); // never bet the business on a run through pirate space
                double tonnes = Math.Floor(Math.Min(Math.Min(here.Stock(good.Id), Hold.FreeM3 / good.VolumePerTonneM3),
                                                    Math.Min(stake / ask, RoomAt(there, good.Id))));
                while (tonnes >= 1 && here.BuyCost(good.Id, tonnes) > stake) tonnes--; // slippage: a big lot costs more than the ask
                double arrives = 1 - danger;
                double profit = tonnes >= 1 ? there.SellRevenue(good.Id, tonnes) * arrives - here.BuyCost(good.Id, tonnes) : 0; // what the lot really earns
                if (tonnes >= 1 && profit > bestProfit) (best, bestProfit) = ((good, tonnes, id, profit), profit);
            }
        }
        return best;
    }
}
