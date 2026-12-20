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

    public string Name { get; }
    public CargoHold Hold { get; }
    public Account Account { get; }
    public double DockSeconds { get; }
    public TraderState State { get; private set; } = TraderState.Docked;
    /// <summary>Market docked at, or the one departed from while travelling.</summary>
    public string Location { get; private set; }
    public string? Destination { get; private set; }
    public string? Carrying { get; private set; }
    public double SecondsLeft { get; private set; }

    public Trader(string name, string location, double holdM3, long credits, double dockSeconds)
    {
        Name = name;
        Location = location;
        Hold = new CargoHold(holdM3);
        Account = new Account(credits);
        DockSeconds = dockSeconds;
        SecondsLeft = dockSeconds;
    }

    internal void Restore(TraderState state, string location, string? destination, string? carrying, double secondsLeft, long credits)
    {
        State = state;
        Location = location;
        Destination = destination;
        Carrying = carrying;
        SecondsLeft = secondsLeft;
        Account.Credits = credits;
    }

    /// <param name="tripSeconds">Flight time between two markets right now.</param>
    public void Tick(double dt, IReadOnlyDictionary<string, Market> markets, EconomyData data, Func<string, string, double> tripSeconds)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        SecondsLeft -= dt;
        if (SecondsLeft > 0) return;
        if (State == TraderState.Travelling)
        {
            Location = Destination!;
            Destination = null;
            State = TraderState.Docked;
            SellAll(markets[Location], data);
            SecondsLeft = DockSeconds;
            return;
        }
        if (Plan(markets, data) is { } plan)
        {
            Trade.Buy(markets[Location], Hold, Account, plan.Good, plan.Tonnes);
            Carrying = plan.Good.Id;
            Destination = plan.To;
            State = TraderState.Travelling;
            SecondsLeft = Math.Max(1, tripSeconds(Location, plan.To));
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

    static double RoomAt(Market market, string id) => Math.Floor(market.Goods.First(g => g.Commodity == id).Capacity - market.Stock(id));

    /// <summary>Best whole-tonne cargo from here to another market by total profit, or null if nothing clears the margin.</summary>
    (CommodityDefinition Good, double Tonnes, string To)? Plan(IReadOnlyDictionary<string, Market> markets, EconomyData data)
    {
        var here = markets[Location];
        (CommodityDefinition Good, double Tonnes, string To)? best = null;
        double bestProfit = 0;
        foreach (var g in here.Goods)
        {
            var good = data.Commodity(g.Commodity);
            long ask = here.AskPrice(good.Id);
            foreach (var (id, there) in markets)
            {
                if (id == Location || !there.Trades(good.Id)) continue;
                long bid = there.BidPrice(good.Id);
                if (bid < ask * (1 + MinMargin)) continue;
                double tonnes = Math.Floor(Math.Min(Math.Min(here.Stock(good.Id), Hold.FreeM3 / good.VolumePerTonneM3),
                                                    Math.Min(Account.Credits / (double)ask, RoomAt(there, good.Id))));
                double profit = (bid - ask) * tonnes;
                if (tonnes >= 1 && profit > bestProfit) (best, bestProfit) = ((good, tonnes, id), profit);
            }
        }
        return best;
    }
}
