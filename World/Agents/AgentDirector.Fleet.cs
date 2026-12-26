using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Agents;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.World.Agents;

/// <summary>
/// Fleet command on the agent detail levels (TD-097): each player-owned fleet ship is a <see cref="FleetAgent"/>
/// executing its order. In loaded space a pooled hull of its model flown by a <see cref="FleetPilot"/> takes over; out of it the
/// deterministic coarse/abstract model flies the same <see cref="ShipState"/> (cargo, propellant, damage), and all
/// costs and profits go through the player's account.
/// </summary>
public partial class AgentDirector
{
    readonly List<FleetAgent> _fleet = new();
    readonly Dictionary<FleetAgent, double> _fleetOwed = new();
    readonly Dictionary<FleetAgent, double> _fleetOutside = new();
    public IReadOnlyList<FleetAgent> FleetAgents => _fleet;
    public IEnumerable<FleetPilot> FleetPilots => GetChildren().OfType<FleetPilot>();
    public FleetPilot? FleetPilotOf(FleetAgent agent) => FleetPilots.FirstOrDefault(p => p.Agent == agent);
    public int FleetPromotions { get; private set; }
    public int FleetDemotions { get; private set; }

    public FleetAgent? FleetAgentByName(string name) => _fleet.FirstOrDefault(a => a.Name == name);
    public bool IsFleetCommanded(string name) => FleetAgentByName(name) is { Order.Kind: not FleetOrderKind.None };

    // IFleetWorld
    public Account PlayerAccount => Economy.Account;
    public IReadOnlyDictionary<string, Market> Markets => Economy.Markets;
    public UniversePosition PlayerPosition => PlayerShip is { } s ? Origin.UniverseOf(s) : WorldOrigin.Offset;
    NVector3 PlayerVelocityN => PlayerShip is { } s ? new NVector3(s.LinearVelocity.X, s.LinearVelocity.Y, s.LinearVelocity.Z) : NVector3.Zero;
    public System.Numerics.Vector3 PlayerVelocity => PlayerVelocityN;
    public void Report(string ship, string message) => Economy.ReportFleet(ship, message);
    ShipController? PlayerShip => GetTree().CurrentScene?.GetNodeOrNull<ShipController>("PlayerShip");

    /// <summary>Creates a fleet agent for every player-owned ship that has none, and drops ships the player took over.</summary>
    public void SyncFleetAgents()
    {
        var owned = Economy.Fleet.ToList();
        foreach (var agent in _fleet.ToList())
        {
            if (owned.Any(t => t.Name == agent.Name)) continue;
            if (FleetPilotOf(agent) is { } pilot) pilot.Release();
            _fleet.Remove(agent);
            _fleetOwed.Remove(agent);
            _fleetOutside.Remove(agent);
        }
        foreach (var trader in owned)
        {
            if (_fleet.Any(a => a.Name == trader.Name)) continue;
            var agent = new FleetAgent(trader.Name, NewShip(trader.Model), Economy.Account, DockPoint(trader.Location), trader.Location);
            _fleet.Add(agent);
            _fleetOwed[agent] = 0;
            _fleetOutside[agent] = 0;
        }
        foreach (var agent in _fleet)
            if (agent.DockedMarket is { } market && owned.FirstOrDefault(t => t.Name == agent.Name) is { } t && t.Location != market)
                t.SyncFleetLocation(market);
    }

    void FleetPhysics(double delta)
    {
        SyncFleetAgents();
        foreach (var a in _fleet)
            if (a.Level != AgentLevel.Full) _fleetOwed[a] = _fleetOwed.GetValueOrDefault(a) + delta;
    }

    void FleetSecond()
    {
        SyncFleetAgents();
        foreach (var a in _fleet.ToList())
        {
            if (a.Level == AgentLevel.Full)
            {
                if (FleetPilotOf(a) is not { } pilot) { a.Level = AgentLevel.Coarse; continue; }
                var at = Origin.UniverseOf(pilot.Ship);
                _fleetOutside[a] = Sectors.IsLoaded(at) ? 0 : _fleetOutside.GetValueOrDefault(a) + 1;
                if (_fleetOutside[a] >= DemoteAfterS)
                    DemoteFleet(a, at.DistanceTo(PlayerPosition) <= AgentLod.CoarseRangeM ? AgentLevel.Coarse : AgentLevel.Abstract);
                continue;
            }
            PayFleet(a);
            var want = AgentLod.Classify(a.Position, PlayerPosition, Sectors, canFly: a.Stage is not (FleetAgent.FleetStage.Docked or FleetAgent.FleetStage.Idle));
            if (want == AgentLevel.Full && !PromoteFleet(a)) want = AgentLevel.Coarse;
            if (want != AgentLevel.Full) a.Level = want;
        }
    }

    void PayFleet(FleetAgent a)
    {
        double owed = _fleetOwed.GetValueOrDefault(a);
        _fleetOwed[a] = 0;
        if (owed > 0 && a.Level != AgentLevel.Full) a.Tick(owed, this);
    }

    bool PromoteFleet(FleetAgent a)
    {
        var pilot = FleetPilots.FirstOrDefault(p => p.Agent == null);
        if (pilot == null) return false;
        if (a.Order.Kind == FleetOrderKind.None) return false;
        var (at, velocity, facing) = a.Promote();
        pilot.Take(a, at, new Vector3(velocity.X, velocity.Y, velocity.Z), new Vector3(facing.X, facing.Y, facing.Z));
        _fleetOutside[a] = 0;
        FleetPromotions++;
        return true;
    }

    public void DemoteFleet(FleetAgent a, AgentLevel level)
    {
        if (FleetPilotOf(a) is not { } pilot) { a.Level = level; return; }
        var v = pilot.Ship.LinearVelocity;
        var at = Origin.UniverseOf(pilot.Ship);
        a.Demote(at, new NVector3(v.X, v.Y, v.Z), level);
        pilot.Release();
        _fleetOwed[a] = 0;
        FleetDemotions++;
    }

    public void FleetArrived(FleetPilot pilot, FleetAgent a)
    {
        a.ArriveFromPilot(this);
        if (a.Stage == FleetAgent.FleetStage.Docked) FleetDocked(pilot, a);
    }

    public void FleetDocked(FleetPilot pilot, FleetAgent a)
    {
        // Inside the hangar: the coarse model holds it at the dock point until the next order.
        var v = pilot.Ship.LinearVelocity;
        var at = Origin.UniverseOf(pilot.Ship);
        a.Demote(at, new NVector3(v.X, v.Y, v.Z), AgentLevel.Coarse);
        pilot.Release();
        _fleetOwed[a] = 0;
    }

    public void FleetEndedMining(FleetPilot pilot, FleetAgent a)
    {
        a.EndMining(this);
    }

    public void FleetLost(FleetPilot pilot, FleetAgent a)
    {
        pilot.Release();
        a.Lost(this);
        a.Level = AgentLevel.Coarse;
        _fleetOwed[a] = 0;
    }

    public bool IssueFleetOrder(string shipName, string text)
    {
        SyncFleetAgents();
        if (FleetAgentByName(shipName) is not { } a) return false;
        if (FleetOrders.Parse(text, Data) is not { } order) return false;
        if (order.Kind == FleetOrderKind.MineAndSell && !(a.CutRateKgPerS > 0)) return false; // most models have no mining laser
        a.Issue(order, this);
        if (a.Level == AgentLevel.Full && FleetPilotOf(a) is null) a.Level = AgentLevel.Coarse;
        return true;
    }

    /// <summary>Places a fleet agent at a point in play (smoke tests): cancels its current leg and lets it be promoted.</summary>
    public void PlaceFleet(string shipName, UniversePosition at)
    {
        SyncFleetAgents();
        if (FleetAgentByName(shipName) is not { } a) return;
        if (FleetPilotOf(a) is { } pilot) pilot.Release();
        a.Level = AgentLevel.Coarse;
        a.Tick(0, this);
        a.Demote(at, System.Numerics.Vector3.Zero, AgentLevel.Coarse);
        _fleetOwed[a] = 0;
        _fleetOutside[a] = 0;
        // Restart the order from the new spot.
        if (a.Order.Kind != FleetOrderKind.None) a.Issue(a.Order with { Point = a.Order.Kind == FleetOrderKind.ComeTo ? PlayerPosition : a.Order.Point }, this);
    }

    public List<FleetAgentSave> CaptureFleet()
    {
        SyncFleetAgents();
        foreach (var a in _fleet)
        {
            if (FleetPilotOf(a) is { } pilot && a.Level == AgentLevel.Full)
            {
                var v = pilot.Ship.LinearVelocity;
                a.Sync(Origin.UniverseOf(pilot.Ship), new NVector3(v.X, v.Y, v.Z));
            }
            else PayFleet(a);
        }
        return _fleet.Select(a => a.Capture()).ToList();
    }

    public void RestoreFleet(IReadOnlyList<FleetAgentSave> saved, IReadOnlyList<ShipState> ships)
    {
        foreach (var p in FleetPilots.Where(p => p.Agent != null).ToList()) p.Release();
        _fleet.Clear();
        _fleetOwed.Clear();
        _fleetOutside.Clear();
        foreach (var (s, i) in saved.Select((s, i) => (s, i)))
        {
            var a = new FleetAgent(s.Name, ships[i], Economy.Account, new UniversePosition(0, 0, 0));
            a.Restore(s, ships[i], Data);
            _fleet.Add(a);
            _fleetOwed[a] = 0;
            _fleetOutside[a] = 0;
        }
        SyncFleetAgents();
    }
}
