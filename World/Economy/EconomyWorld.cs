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

    public override void _Ready() => Callable.From(SpawnTraders).CallDeferred(); // after the ships are ready

    void SpawnTraders()
    {
        // Traders fly the same ship the player does: its hold and its drive.
        var reference = GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup).OfType<Gameplay.Ships.ShipController>().First();
        _drive = reference.State.Drive?.Definition;
        foreach (var t in Data.Traders)
            _traders.Add(new Trader(t.Name, t.Start, reference.State.Cargo.CapacityM3, Data.TraderCredits, Data.DockSeconds));
    }

    /// <summary>A trader arrived at (true) or left (false) a market; presentation and traffic listen.</summary>
    public event System.Action<Trader, string, bool>? TraderMoved;

    public override void _PhysicsProcess(double delta)
    {
        foreach (var market in _markets.Values) market.Tick(delta);
        foreach (var trader in _traders)
        {
            var (state, location) = (trader.State, trader.Location);
            trader.Tick(delta, _markets, Data, TripSeconds, RaidChance);
            if (trader.State == state) continue;
            if (trader.State == Trader.TraderState.Travelling) TraderMoved?.Invoke(trader, location, false);
            else TraderMoved?.Invoke(trader, trader.Location, true);
        }
    }

    /// <summary>Flight time between two stations' markets right now, from where the stations are.</summary>
    double TripSeconds(string from, string to)
    {
        var a = Station(from); var b = Station(to);
        if (a == null || b == null || _drive == null) return 3600;
        return Simulation.Ships.LongRangeDrive.EstimateTripSeconds(_drive, a.UniversePos.DistanceTo(b.UniversePos));
    }

    /// <summary>Chance a straight route between two stations gets raided: every pirate zone it crosses gets a try.</summary>
    double RaidChance(string from, string to)
    {
        var a = Station(from); var b = Station(to);
        if (a == null || b == null) return 0;
        double safe = 1;
        foreach (var zone in Data.RaidZones)
            if (zone.Covers(a.UniversePos, b.UniversePos)) safe *= 1 - zone.ChancePerPass;
        return 1 - safe;
    }

    public Stations.OrbitalAnchor? Station(string marketId) =>
        GetTree().GetNodesInGroup(Stations.OrbitalAnchor.Group).OfType<Stations.OrbitalAnchor>().FirstOrDefault(s => s.MarketId == marketId);
}
