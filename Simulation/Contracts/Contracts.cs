using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Factions;

namespace ByteNOVA.Simulation.Contracts;

public enum ContractKind { Delivery, Bounty }

/// <summary>A job a faction offers or the player holds (saved as is).</summary>
public sealed class Contract
{
    public string Id { get; set; } = "";
    public ContractKind Kind { get; set; }
    /// <summary>The faction that offers and pays.</summary>
    public string Issuer { get; set; } = "";
    /// <summary>Delivery: the market to deliver to.</summary>
    public string? Station { get; set; }
    /// <summary>Delivery: the good. Bounty: the faction whose ships count.</summary>
    public string Target { get; set; } = "";
    /// <summary>Delivery: tonnes. Bounty: ships to destroy.</summary>
    public double Amount { get; set; }
    public double Progress { get; set; }
    public long Reward { get; set; }
    /// <summary>Game time (s) the offer leaves the board, or the accepted job's deadline.</summary>
    public double UntilS { get; set; }

    public string Describe(EconomyData data) => Kind == ContractKind.Delivery
        ? $"Deliver {Amount:0} t {data.Commodities.FirstOrDefault(c => c.Id == Target)?.Name.ToLowerInvariant() ?? Target} to {data.Markets.FirstOrDefault(m => m.Id == Station)?.Name ?? Station}"
        : $"Destroy {Amount:0} {Target} ships ({Progress:0}/{Amount:0})";
}

/// <summary>
/// The job board and the player's accepted contracts (TD-080). Offers come from the live simulation and are renewed
/// every <see cref="BoardPeriodS"/>: a delivery wherever a station is short of a good (stock under half its target, or
/// a plant starved of an input, TD-076), offered by the station's faction; a bounty on pirates from the Authority, paid
/// more the better the player's standing. A faction hostile to the player offers nothing. Done: paid, and the issuer
/// thinks better of the player; past the deadline: failed, and it thinks worse.
/// </summary>
public sealed class ContractBook
{
    public const double BoardPeriodS = 7200, DeliveryS = 3 * 3600, BountyS = 2 * 3600;
    public const double DoneStanding = 5, FailedStanding = -5;
    /// <summary>Delivery pay over the station's asking price for the goods.</summary>
    public const double DeliveryPremium = 1.3;
    public const long BountyPerShip = 1500;

    readonly List<Contract> _offers = new(), _active = new();
    long _period = -1;
    public IReadOnlyList<Contract> Offers => _offers;
    public IReadOnlyList<Contract> Active => _active;

    /// <summary>Renews the board when a period starts (<paramref name="force"/>: now), and fails jobs past their deadline.</summary>
    /// <param name="pirateShips">How many pirate ships fly (TD-091): bounties scale with it, and none is posted when there are none; null: unknown.</param>
    public void Refresh(double now, IReadOnlyDictionary<string, Market> markets, EconomyData data, Reputation reputation, double holdM3, bool force = false,
                        int? pirateShips = null)
    {
        foreach (var c in _active.Where(c => now > c.UntilS).ToList())
        {
            _active.Remove(c);
            reputation.Adjust(c.Issuer, FailedStanding);
        }
        long period = (long)(now / BoardPeriodS);
        if (period == _period && !force) return;
        _period = period;
        _offers.Clear();
        double until = (period + 1) * BoardPeriodS;
        foreach (var (id, market) in markets)
        {
            if (reputation.MarketOwner(id) is not { } owner || reputation.AreHostile(Reputation.Player, owner.Id)) continue;
            var starved = market.Recipes.Where(r => market.Status(r.Id) == RecipeStatus.Starved).SelectMany(r => r.Inputs.Keys).ToHashSet();
            var need = market.Goods
                .Select(g => (g, ratio: market.Stock(g.Commodity) / g.Target))
                .Where(x => x.ratio < 0.5 || starved.Contains(x.g.Commodity))
                .OrderBy(x => x.ratio).FirstOrDefault();
            if (need.g == null) continue;
            var good = data.Commodity(need.g.Commodity);
            double tonnes = Math.Floor(Math.Min(need.g.Target - market.Stock(good.Id), holdM3 / good.VolumePerTonneM3));
            if (tonnes < 1) continue;
            _offers.Add(new Contract
            {
                Id = $"d{period}-{id}", Kind = ContractKind.Delivery, Issuer = owner.Id, Station = id, Target = good.Id, Amount = tonnes,
                Reward = (long)Math.Ceiling(tonnes * market.AskPrice(good.Id) * DeliveryPremium), UntilS = until,
            });
        }
        const string authority = "halden_authority", pirates = "pirates";
        if (reputation.Faction(authority) != null && reputation.Faction(pirates) != null && !reputation.AreHostile(Reputation.Player, authority) && pirateShips != 0)
        {
            int ships = Math.Min(reputation.Standing(authority) >= 25 ? 3 : 2, pirateShips ?? int.MaxValue);
            double strength = pirateShips is { } n ? 0.5 + 0.25 * n : 1; // a stronger gang is a bigger threat: the Authority pays more per ship
            _offers.Add(new Contract
            {
                Id = $"b{period}", Kind = ContractKind.Bounty, Issuer = authority, Target = pirates, Amount = ships,
                Reward = (long)(ships * BountyPerShip * strength * (1 + Math.Max(0, reputation.Standing(authority)) / 100)), UntilS = until,
            });
        }
        _offers.RemoveAll(o => _active.Any(a => a.Id == o.Id)); // already taken
    }

    public Contract? Accept(string id, double now)
    {
        if (_offers.FirstOrDefault(o => o.Id == id) is not { } offer) return null;
        _offers.Remove(offer);
        offer.UntilS = now + (offer.Kind == ContractKind.Delivery ? DeliveryS : BountyS);
        _active.Add(offer);
        return offer;
    }

    /// <summary>Docked at <paramref name="marketId"/>: hands in every delivery for it the hold can fill. The goods go into the station's stock.</summary>
    public List<Contract> Deliver(string marketId, Market market, CargoHold hold, Account account, EconomyData data, Reputation reputation)
    {
        var done = new List<Contract>();
        foreach (var c in _active.Where(c => c.Kind == ContractKind.Delivery && c.Station == marketId).ToList())
        {
            if (hold.Tonnes(c.Target) < c.Amount - 1e-9) continue;
            hold.Remove(data.Commodity(c.Target), c.Amount);
            market.Change(c.Target, c.Amount);
            Complete(c, account, reputation);
            done.Add(c);
        }
        return done;
    }

    /// <summary>The player destroyed a ship of this faction: bounties on it count it.</summary>
    public List<Contract> ShipDestroyed(string faction, Account account, Reputation reputation)
    {
        var done = new List<Contract>();
        foreach (var c in _active.Where(c => c.Kind == ContractKind.Bounty && c.Target == faction).ToList())
        {
            c.Progress++;
            if (c.Progress < c.Amount) continue;
            Complete(c, account, reputation);
            done.Add(c);
        }
        return done;
    }

    void Complete(Contract c, Account account, Reputation reputation)
    {
        _active.Remove(c);
        account.Credits += c.Reward;
        reputation.Adjust(c.Issuer, DoneStanding);
    }

    /// <summary>Accepted contracts for the world save (the board is renewed from the simulation on load).</summary>
    public List<Contract> Capture() => _active.ToList();

    public void Restore(IEnumerable<Contract> active)
    {
        _active.Clear();
        _active.AddRange(active.Where(c => c.Amount > 0 && double.IsFinite(c.UntilS)));
        _period = -1;
    }
}
