using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Economy;

/// <summary>
/// Makes trader traffic physical where the player can see it: when a trader arrives at or leaves a station that is near
/// (not parked), a pooled ship flies that leg. Elsewhere traders stay abstract. A departure that is due to be raided is
/// jammed at the jump point and the pirates come for it: board it (20 s within 300 m) and the cargo is lost; destroy the
/// pirates first and the raid is called off. AI ships hostile to the raiders within <see cref="ResponseRangeM"/> answer the
/// mayday (an authority patrol); the reward and the traders' thanks go to the player only if the player destroyed a raider.
/// </summary>
public partial class TrafficController : Node
{
    [Export] public EconomyWorld Economy { get; set; } = null!;
    [Export] public Universe.WorldOrigin Origin { get; set; } = null!;
    [Export] public float BoardingRangeM { get; set; } = 300f;
    [Export] public float BoardingSeconds { get; set; } = 20f;
    [Export] public float GiveUpSeconds { get; set; } = 600f;
    /// <summary>What a rescued trader pays (to whoever is listening: the player).</summary>
    [Export] public long RescueReward { get; set; } = 1500;
    /// <summary>Ships hostile to the raiders this close to a mayday come to help, m.</summary>
    [Export] public float ResponseRangeM { get; set; } = 30000f;

    sealed class Raid
    {
        public required Trader Trader;
        public required TrafficPilot Pilot;
        public required List<AiPilot> Pirates;
        public required List<AiPilot> Responders;
        public bool PlayerFought; // the player destroyed one of the raiders
        public float Boarding, Age;
    }

    readonly List<Raid> _raids = new();

    /// <summary>Latest radio traffic (maydays, outcomes) and when it came in (game time, s).</summary>
    public string Comms { get; private set; } = "";
    public double CommsAt { get; private set; } = double.NegativeInfinity;
    /// <summary>Seconds since the last radio message.</summary>
    public double CommsAge => _time - CommsAt;
    double _time;

    CombatWorld Combat => Pilots.First().Combat;

    public override void _Ready()
    {
        Economy.TraderMoved += OnTraderMoved;
        Combat.ShipEventRaised += OnShipEvent;
        ProcessPhysicsPriority = 1; // after CombatWorld: a raider's destruction (and who did it) is known before the raid is judged
    }

    public override void _ExitTree()
    {
        Economy.TraderMoved -= OnTraderMoved;
        Combat.ShipEventRaised -= OnShipEvent;
    }

    void OnShipEvent(ShipController ship, Simulation.Ships.ShipEvent e)
    {
        if (e.Kind == Simulation.Ships.ShipEventKind.Destroyed && ship.Faction != Simulation.Factions.Reputation.Player) // the player's own: PlayerRespawn
        {
            // An AI ship dies: its hulk stays with the cargo of record (a trader's real hold, else the ship's own) (TD-081).
            var trader = Pilots.FirstOrDefault(p => p.Ship == ship)?.TraderName is { } name ? Economy.Traders.FirstOrDefault(t => t.Name == name) : null;
            Wreck.Leave(ship, trader?.Hold ?? ship.State.Cargo, Economy.Data);
        }
        if (e.Kind != Simulation.Ships.ShipEventKind.Destroyed || Combat.ShipById(e.SourceId) is not { Faction: Simulation.Factions.Reputation.Player }) return;
        foreach (var raid in _raids)
            if (raid.Pirates.Any(p => p.Ship == ship)) raid.PlayerFought = true;
    }

    void OnTraderMoved(Trader trader, string marketId, bool arrived)
    {
        if (Economy.Station(marketId) is not { } station || !station.GetChild<Node3D>(0).Visible) return;
        Launch(station, arrived, trader.Name, trader);
    }

    /// <summary>Fly a traffic leg at a station with a free pooled ship. False if all are busy.</summary>
    public bool Launch(Stations.OrbitalAnchor station, bool arriving, string traderName, Trader? trader = null)
    {
        var pilot = GetChildren().OfType<TrafficPilot>().FirstOrDefault(p => !p.Busy);
        if (pilot == null) return false;
        pilot.Ship = PlayerShipSwap.Of(this)?.PoolHull(pilot, pilot.Ship, trader?.Model ?? Trader.DefaultModel) ?? pilot.Ship;
        Origin.Release(pilot.Ship); // an idle pool ship may have been parked far away
        pilot.Fly(station, arriving, traderName);
        if (!arriving && trader is { RaidPending: true }) StartRaid(trader, pilot);
        return true;
    }

    void StartRaid(Trader trader, TrafficPilot pilot)
    {
        var reputation = pilot.Combat.Reputation; // the player is never a raider or a responder: AI ships only
        var active = GetTree().GetNodesInGroup(CombatWorld.ShipGroup).OfType<ShipController>()
            .Select(s => s.GetNodeOrNull<AiPilot>("AiPilot"))
            .OfType<AiPilot>()
            .Where(p => p.ProcessMode != ProcessModeEnum.Disabled && p.Alive && WorldOrigin.Together(p.Ship, pilot.Ship))
            .ToList();
        var pirates = active.Where(p => reputation.AreHostile(p.Ship.Faction, pilot.Ship.Faction)).ToList();
        if (pirates.Count == 0) return; // nobody to come: the raid stays abstract
        var responders = active.Where(p => !pirates.Contains(p) && !reputation.AreHostile(p.Ship.Faction, pilot.Ship.Faction)
                                           && pirates.Any(r => reputation.AreHostile(p.Ship.Faction, r.Ship.Faction))
                                           && WorldOrigin.Together(p.Ship, pilot.Ship) && p.Ship.GlobalPosition.DistanceTo(pilot.Ship.GlobalPosition) < ResponseRangeM).ToList();
        pilot.Jammed = true;
        _raids.Add(new Raid { Trader = trader, Pilot = pilot, Pirates = pirates, Responders = responders });
        Say($"MAYDAY: {trader.Name} jammed at the jump point off {pilot.Station!.DisplayName}. Pirates inbound.");
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _time += delta;
        for (int i = _raids.Count - 1; i >= 0; i--)
        {
            var raid = _raids[i];
            raid.Age += dt;
            var ship = raid.Pilot.Ship;
            if (!raid.Pilot.Busy) // the trader's ship was destroyed (or its station parked): the cargo is gone either way
            {
                End(raid, $"{raid.Trader.Name}: contact lost. Its cargo will not arrive.");
                continue;
            }
            var point = ship.GlobalPosition;
            var hunters = raid.Pirates.Where(p => p.Alive).ToList();
            if (hunters.Count == 0)
            {
                raid.Trader.CancelRaid();
                raid.Pilot.Release();
                if (raid.PlayerFought)
                {
                    Economy.Account.Credits += RescueReward;
                    raid.Pilot.Combat.Reputation.PlayerRescued(ship.Faction);
                }
                End(raid, $"{raid.Trader.Name}: pirates driven off. Jumping out with the cargo."
                          + (raid.PlayerFought ? $" Thank you: {RescueReward:N0} cr sent." : ""));
                continue;
            }
            foreach (var p in hunters.Concat(raid.Responders)) p.Divert(point);
            bool alongside = hunters.Any(p => p.Ship.GlobalPosition.DistanceTo(point) < BoardingRangeM);
            raid.Boarding = alongside ? raid.Boarding + dt : 0f;
            if (raid.Boarding >= BoardingSeconds || raid.Age >= GiveUpSeconds)
            {
                raid.Pilot.Release();
                End(raid, $"{raid.Trader.Name}: boarded, cargo taken. Jumping out empty.");
            }
        }
    }

    void End(Raid raid, string message)
    {
        foreach (var p in raid.Pirates.Concat(raid.Responders)) p.ReturnHome();
        _raids.Remove(raid);
        Say(message);
    }

    void Say(string message)
    {
        Comms = message;
        CommsAt = _time;
        GD.Print($"[comms] {message}");
    }

    public bool RaidUnderway => _raids.Count > 0;
    public IEnumerable<TrafficPilot> Pilots => GetChildren().OfType<TrafficPilot>();
}
