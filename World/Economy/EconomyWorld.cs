using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.World.Economy;

/// <summary>Every market in the system, running on game time whether or not the player is near; and the player's account.</summary>
public partial class EconomyWorld : Node
{
    public const string Group = "economy";

    [Export] public string DataPath { get; set; } = "res://Data/Economy/halden_economy.json";
    [Export] public long StartingCredits { get; set; } = 5000;

    public EconomyData Data { get; private set; } = null!;
    public Account Account { get; private set; } = null!;
    readonly Dictionary<string, Market> _markets = new();
    readonly List<Trader> _traders = new();
    public IReadOnlyList<Trader> Traders => _traders;
    /// <summary>Goods the pirates have stolen and not yet loaded into a ship (TD-081). shortcut: not saved.</summary>
    public Simulation.Economy.CargoHold PirateStash { get; } = new(1e6);
    public IEnumerable<Trader> Fleet => _traders.Where(t => t.PlayerOwned);
    /// <summary>The job board and the player's accepted contracts (TD-080).</summary>
    public Simulation.Contracts.ContractBook Contracts { get; } = new();
    Gameplay.Combat.CombatWorld? _combat;
    /// <summary>Latest fleet report for the comms display (TD-097) and how long ago it came in.</summary>
    public string FleetComms { get; private set; } = "";
    public double FleetCommsAt { get; private set; } = double.NegativeInfinity;
    public double FleetCommsAge => _time - FleetCommsAt;
    double _time;
    double _contractClock;
    double _wageClock;
    float _holdM3 = 8f;
    Simulation.Ships.LongRangeDriveDefinition? _drive;

    public override void _EnterTree()
    {
        AddToGroup(Group);
        using var file = FileAccess.Open(DataPath, FileAccess.ModeFlags.Read);
        Data = EconomyData.FromJson(file.GetAsText(), DataPath);
        foreach (var m in Data.Markets) _markets[m.Id] = new Market(m, Data);
        Account = new Account(StartingCredits);
    }

    public Market? Market(string id) => _markets.GetValueOrDefault(id);
    public IReadOnlyDictionary<string, Market> Markets => _markets;

    /// <summary>
    /// Adds or replaces a station market (TD-100: a player station's market gains goods and recipes as modules build).
    /// With <paramref name="previous"/>, stock of goods it still trades carries over.
    /// </summary>
    public Market RegisterMarket(MarketDefinition definition, Market? previous = null)
    {
        var market = new Market(definition, Data);
        if (previous != null)
            foreach (var g in definition.Goods)
                if (previous.Trades(g.Commodity)) market.SetStock(g.Commodity, previous.Stock(g.Commodity));
        _markets[definition.Id] = market;
        return market;
    }

    public override void _Ready() => Callable.From(SpawnTraders).CallDeferred(); // after the ships are ready

    void SpawnTraders()
    {
        // Traders fly the same ship the player does: its hold and its drive.
        var reference = GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup).OfType<Gameplay.Ships.ShipController>().First();
        _drive = reference.State.Drive?.Definition;
        _holdM3 = reference.State.Cargo.CapacityM3 is var c and > 0 ? (float)c : _holdM3;
        foreach (var t in Data.Traders)
            _traders.Add(new Trader(t.Name, t.Start, reference.State.Cargo.CapacityM3, Data.TraderCredits, Data.DockSeconds)
                         { Goods = t.Goods.Count > 0 ? t.Goods.ToHashSet() : null });
        _combat = GetTree().GetFirstNodeInGroup(Gameplay.Combat.CombatWorld.WorldGroup) as Gameplay.Combat.CombatWorld;
        if (_combat != null) _combat.PlayerDestroyedShip += faction => Contracts.ShipDestroyed(faction, Account, _combat.Reputation);
    }

    /// <summary>Game time from the star system (what saves and deadlines use), s.</summary>
    public double Now => GetTree().GetFirstNodeInGroup(Stations.OrbitalAnchor.Group) is Stations.OrbitalAnchor a ? a.System.TimeS : 0;

    /// <summary>Renews the job board if a period has started (or now, <paramref name="force"/>) and fails overdue jobs.</summary>
    public void RefreshContracts(bool force = false)
    {
        if (_combat != null) Contracts.Refresh(Now, _markets, Data, _combat.Reputation, _holdM3, force, Agents?.Factions?.PirateShips);
    }

    /// <summary>A trader arrived at (true) or left (false) a market; presentation and traffic listen.</summary>
    public event System.Action<Trader, string, bool>? TraderMoved;

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        foreach (var market in _markets.Values) market.Tick(delta);
        _contractClock -= delta;
        if (_contractClock <= 0 && _combat != null) // the board follows the markets; no need every tick
        {
            _contractClock = 1;
            RefreshContracts();
        }
        _wageClock += delta;
        if (_wageClock >= 3600) // captains are paid by the hour (and still paid when the account runs dry: debt)
        {
            _wageClock -= 3600;
            Account.Credits -= Data.CaptainWagePerHour * Fleet.Count();
        }
        foreach (var trader in _traders)
        {
            if (Agents is { } fleetDirector && fleetDirector.IsFleetCommanded(trader.Name)) continue; // its fleet agent flies and trades for it (TD-097)
            var (state, location, raids) = (trader.State, trader.Location, trader.TimesRaided);
            var factions = Agents?.Factions; // TD-091: raids out of sight are encounters with the pirates hunting there
            trader.Tick(delta, _markets, Data, TripSeconds, RaidChance,
                        factions == null ? null : (from, to) => Station(from) is { } a && Station(to) is { } b && factions.Raid(a.UniversePos, b.UniversePos, trader.Name));
            if (trader.TimesRaided != raids) // the pirates took it home: their next ships carry it
                foreach (var (id, tonnes) in trader.Stolen) { PirateStash.Add(Data.Commodity(id), tonnes); factions?.Stolen(tonnes); }
            if (trader.State == state) continue;
            if (trader.State == Trader.TraderState.Travelling) TraderMoved?.Invoke(trader, location, false);
            else TraderMoved?.Invoke(trader, trader.Location, true);
        }
    }

    Agents.AgentDirector? Agents => GetTree().GetFirstNodeInGroup(World.Agents.AgentDirector.Group) as Agents.AgentDirector;

    /// <summary>A fleet ship's report for the comms display (MFD, wrist).</summary>
    public void ReportFleet(string ship, string message)
    {
        FleetComms = $"{ship}: {message}";
        FleetCommsAt = _time;
        GD.Print($"[fleet comms] {FleetComms}");
    }

    /// <summary>
    /// Gives an order to one fleet ship from a comms console (TD-097): "trade route A->B", "mine at field X and sell at Y",
    /// "escort me", "come to my position", "dock and wait [at S]". Returns the console's reply.
    /// </summary>
    public string IssueFleetOrder(string ship, string text)
    {
        var order = Simulation.Agents.FleetOrders.Parse(text, Data);
        if (order == null) return "Unknown order. Try: trade route A -> B | mine at field X and sell at Y | escort me | come to my position | dock and wait";
        if (Agents is not { } agents || agents.FleetAgentByName(ship) == null) return $"No fleet ship named {ship}.";
        return agents.IssueFleetOrder(ship, text) ? $"{ship}: {order.Describe()}" : $"{ship} cannot take that order.";
    }

    /// <summary>Flight time between two stations' markets right now, from where the stations are.</summary>
    double TripSeconds(string from, string to)
    {
        var a = Station(from); var b = Station(to);
        if (a == null || b == null || _drive == null) return 3600;
        return Simulation.Ships.LongRangeDrive.EstimateTripSeconds(_drive, a.UniversePos.DistanceTo(b.UniversePos));
    }

    /// <summary>Buy a ship and hire a captain to trade for the player from this market. False if the player can't afford it.</summary>
    public Trader? HireTrader(string marketId)
    {
        if (!_markets.ContainsKey(marketId) || Account.Credits < Data.FleetShipPrice) return null;
        Account.Credits -= Data.FleetShipPrice;
        return AddFleetTrader(null, marketId, Trader.DefaultModel);
    }

    /// <summary>
    /// Buys a yard ship at this station (TD-086). The ship the player came in (<paramref name="old"/>, a definition id) joins the fleet with a hired captain,
    /// trading from here like a ship bought with <see cref="HireTrader"/>. Null (nothing charged) if not sold here or unaffordable.
    /// </summary>
    public Trader? TradeIn(Simulation.Economy.ShipOffer offer, string marketId, string old)
    {
        if (!_markets.ContainsKey(marketId) || !Simulation.Economy.Shipyard.Buy(Account, offer, marketId)) return null;
        return AddFleetTrader(null, marketId, old);
    }

    /// <summary>The player takes over a fleet ship (TD-066): it stops trading, and what it carries is now in <paramref name="into"/>.</summary>
    public void TakeOver(Trader ship, Simulation.Economy.CargoHold into)
    {
        _traders.Remove(ship);
        Simulation.Economy.Salvage.MoveAll(ship.Hold, into, Data);
    }

    /// <summary>A fleet ship of this model with its real hold; null <paramref name="name"/>: a new one, named after the model. A model this build doesn't have becomes a Kestrel.</summary>
    Trader AddFleetTrader(string? name, string marketId, string model)
    {
        var swap = Gameplay.Ships.PlayerShipSwap.Of(this);
        var hull = (swap?.Hull(model) ?? swap?.Hull(Trader.DefaultModel))?.State;
        name ??= Simulation.Economy.Shipyard.FleetName(hull?.Definition.Model ?? "Kestrel", _traders.Select(t => t.Name));
        var trader = new Trader(name, marketId, hull?.Cargo.CapacityM3 ?? _holdM3, Account, Data.DockSeconds, playerOwned: true) { Model = hull?.Definition.Id ?? Trader.DefaultModel };
        _traders.Add(trader);
        return trader;
    }

    /// <summary>Before restoring a save: recreate the player's fleet so the save can fill it in.</summary>
    public void PrepareFleet(Simulation.Persistence.WorldSaveData save)
    {
        _traders.RemoveAll(t => t.PlayerOwned);
        foreach (var t in save.Traders.Where(t => t.PlayerOwned)) AddFleetTrader(t.Name, t.Location, t.Model ?? Trader.DefaultModel);
    }

    /// <summary>Chance a straight route between two stations gets raided: every pirate zone it crosses gets a try.</summary>
    double RaidChance(string from, string to)
    {
        var a = Station(from); var b = Station(to);
        if (a == null || b == null) return 0;
        return Agents?.Factions is { } factions ? factions.RaidRisk(a.UniversePos, b.UniversePos) : Data.RaidChance(a.UniversePos, b.UniversePos);
    }

    public Stations.OrbitalAnchor? Station(string marketId) =>
        GetTree().GetNodesInGroup(Stations.OrbitalAnchor.Group).OfType<Stations.OrbitalAnchor>().FirstOrDefault(s => s.MarketId == marketId);
}
