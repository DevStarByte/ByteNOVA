using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Agents;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Agents;

/// <summary>
/// Warships on the agent detail levels (TD-091): every pirate and patrol is a <see cref="WarshipAgent"/> in the
/// <see cref="FactionWorld"/>. In loaded space an agent takes a pooled hull of its faction (the scene's pirate and patrol
/// ships, <see cref="AiPilot.Managed"/>) placed where the model has it; out of it the model flies it. A ship destroyed in
/// play is the faction's loss (no respawn from thin air); new ones come from its yard when it can pay.
/// </summary>
public partial class AgentDirector : IFactionHost
{
    public FactionWorld? Factions { get; private set; }
    readonly Dictionary<WarshipAgent, AiPilot> _bound = new();
    readonly Dictionary<WarshipAgent, double> _warOutside = new();
    readonly Dictionary<WarshipAgent, (WarshipTask, UniversePosition, string?)> _applied = new();
    double _warOwed;
    CombatWorld? _combat;
    public int WarPromotions { get; private set; }
    public int WarDemotions { get; private set; }

    /// <summary>The scene's managed pirate and patrol hulls (bound or idle).</summary>
    public IEnumerable<AiPilot> WarPool => GetTree().GetNodesInGroup(CombatWorld.ShipGroup).OfType<ShipController>()
        .Select(s => s.GetNodeOrNull<AiPilot>("AiPilot")).OfType<AiPilot>().Where(p => p.Managed);
    public AiPilot? PilotOf(WarshipAgent agent) => _bound.GetValueOrDefault(agent);
    public bool IsBound(WarshipAgent agent) => _bound.ContainsKey(agent);

    public CargoHold PirateStash => Economy.PirateStash;

    public double TripSeconds(double distanceM) =>
        Pilots.First().Ship.State.Drive?.Definition is { } drive ? Simulation.Ships.LongRangeDrive.EstimateTripSeconds(drive, distanceM) : 3600;

    public bool Raided(UniversePosition from, UniversePosition to, string victim) => Factions?.Raid(from, to, victim) ?? false;

    void SpawnFactions()
    {
        _combat = GetTree().GetFirstNodeInGroup(CombatWorld.WorldGroup) as CombatWorld;
        if (_combat == null) return;
        var pool = WarPool.ToList();
        var starts = pool.GroupBy(p => p.Ship.Faction).ToDictionary(g => g.Key,
            g => (IReadOnlyList<UniversePosition>)g.OrderBy(p => p.Ship.Name.ToString(), StringComparer.Ordinal).Select(p => WorldOrigin.ToUniverse(p.Ship)).ToList());
        Factions = new FactionWorld(_combat.Reputation.Factions, Data, this, starts);
        Factions.ShipLost += a => { if (_bound.Remove(a, out var p)) p.Unbind(); };
        foreach (var p in pool) p.Unbind(); // hulls wait in the pool until an agent takes one
        _combat.ShipEventRaised += OnWarEvent;
        ClassifyWarships(); // agents start where the scene's ships stood: each takes its own hull back at once
        ApplyOrders();
    }

    public override void _ExitTree()
    {
        if (_combat != null) _combat.ShipEventRaised -= OnWarEvent;
    }

    /// <summary>Once a second: the faction model (out-of-sight ships, strategy), levels, and orders to physical pilots.</summary>
    void WarSecond()
    {
        if (Factions == null) return;
        Factions.Tick(_warOwed, s => _bound.ContainsKey(s));
        _warOwed = 0;
        ClassifyWarships();
        ApplyOrders();
    }

    void ClassifyWarships()
    {
        foreach (var agent in Factions!.Ships.ToList())
        {
            if (_bound.TryGetValue(agent, out var pilot))
            {
                var at = Origin.UniverseOf(pilot.Ship);
                if (Rotation(pilot) is { Jump: not null }) { _warOutside[agent] = 0; continue; } // mid-jump on its drive: demote once it drops out
                _warOutside[agent] = Sectors.IsLoaded(at) ? 0 : _warOutside.GetValueOrDefault(agent) + 1;
                if (_warOutside[agent] >= DemoteAfterS) DemoteWarship(agent, at.DistanceTo(Player(at)) <= AgentLod.CoarseRangeM ? AgentLevel.Coarse : AgentLevel.Abstract);
                continue;
            }
            // A free hull already in play was placed by someone else (a raid, a rescue, a test): take it even when the
            // model's last position is far from the player.
            bool placed = WarPool.Any(p => !p.Bound && p.Ship.Faction == agent.Faction
                                           && p.Ship.State.Definition.Id == agent.Ship.Definition.Id
                                           && p.Ship.Visible && p.Ship.CanProcess());
            var want = placed ? AgentLevel.Full : AgentLod.Classify(agent.Position, Player(agent.Position), Sectors, canFly: !agent.Jumping);
            if (want == AgentLevel.Full && !BindWarship(agent)) want = AgentLevel.Coarse; // no free hull: stays coarse and close
            if (want != AgentLevel.Full) agent.Level = want;
        }
    }

    bool BindWarship(WarshipAgent agent)
    {
        var free = WarPool.Where(p => !p.Bound && p.Ship.Faction == agent.Faction && p.Ship.State.Definition.Id == agent.Ship.Definition.Id).ToList();
        var pilot = free.Where(p => p.Ship.Visible && p.Ship.CanProcess()).OrderBy(p => Origin.UniverseOf(p.Ship).DistanceTo(agent.Position)).FirstOrDefault()
                    ?? free.OrderBy(p => Origin.UniverseOf(p.Ship).DistanceTo(agent.Position)).FirstOrDefault();
        if (pilot == null) return false;
        var hullAt = Origin.UniverseOf(pilot.Ship);
        // A pooled hull is hidden and disabled. One already in play was placed by someone else (a raid, a test, a reset):
        // take its place and state instead of teleporting it back to the model's old position.
        bool placed = pilot.Ship.Visible && pilot.Ship.CanProcess();
        Origin.Release(pilot.Ship);
        if (!placed && WorldOrigin.Near(agent.Position, double.MaxValue) is { } near) Bubbles.Enter(pilot.Ship, near); // into the space of the player who sees it
        var here = WorldOrigin.ToWorld(agent.Position, pilot.Ship);
        if (placed)
        {
            var pv = pilot.Ship.LinearVelocity;
            var pat = hullAt;
            agent.Ship = pilot.Ship.State;
            agent.Sync(pat, new System.Numerics.Vector3(pv.X, pv.Y, pv.Z));
        }
        var at = placed ? pilot.Ship.GlobalPosition : here;
        var av = placed ? pilot.Ship.LinearVelocity : new Vector3(agent.Velocity.X, agent.Velocity.Y, agent.Velocity.Z);
        var facing = placed ? pilot.Ship.GlobalBasis.Z : av.LengthSquared() > 1e-6f ? av : WorldOrigin.ToWorld(agent.LegTo, pilot.Ship) - here;
        pilot.Bind(agent.Ship, at, av, facing);
        agent.Level = AgentLevel.Full;
        _bound[agent] = pilot;
        _warOutside[agent] = 0;
        _applied.Remove(agent);
        LastPromotionErrorM = WorldOrigin.ToUniverse(pilot.Ship).DistanceTo(agent.Position);
        WarPromotions++;
        return true;
    }

    public void DemoteWarship(WarshipAgent agent, AgentLevel level)
    {
        if (!_bound.Remove(agent, out var pilot)) return;
        var v = pilot.Ship.LinearVelocity;
        var at = Origin.UniverseOf(pilot.Ship);
        agent.Sync(at, new System.Numerics.Vector3(v.X, v.Y, v.Z));
        if (Rotation(pilot) is { AtStation: true }) agent.Assign(WarshipTask.Home, at); // keeps its station post until its faction orders otherwise
        pilot.Unbind();
        agent.Level = level;
        WarDemotions++;
    }

    /// <summary>Tells each physical pilot its faction's orders (home, route) when they change; a pilot answering a mayday finishes first.</summary>
    void ApplyOrders()
    {
        foreach (var (agent, pilot) in _bound)
        {
            var key = (agent.Task, agent.Anchor, agent.Zone);
            if (_applied.TryGetValue(agent, out var done) && done == key) continue;
            if (pilot.Diverted || RotationBusy(pilot)) continue;
            pilot.SetHomeAt(agent.Anchor);
            if (agent.Task == WarshipTask.Patrol && agent.Beat.Count > 1)
            {
                pilot.SetRoute(agent.Beat.Select(b => { var d = b - agent.Anchor; return new Vector3(d.X, d.Y, d.Z); }).ToArray());
                pilot.FollowRoute = true;
            }
            else
            {
                pilot.SetRoute(Array.Empty<Vector3>());
                pilot.FollowRoute = false;
            }
            _applied[agent] = key;
        }
    }

    /// <summary>A duty rotation (TD-071) is flying this pilot to or at its station post: let it.</summary>
    bool RotationBusy(AiPilot pilot) => Rotation(pilot) is { } r && (r.AtStation || r.Jump != null);

    PatrolRotation? Rotation(AiPilot pilot) => GetParent().GetChildren().OfType<PatrolRotation>().FirstOrDefault(r => r.Pilot == pilot);

    void OnWarEvent(ShipController ship, Simulation.Ships.ShipEvent e)
    {
        if (e.Kind != Simulation.Ships.ShipEventKind.Destroyed || Factions == null) return;
        var agent = _bound.FirstOrDefault(b => b.Value.Ship == ship).Key;
        if (agent == null) return;
        string? by = _combat?.ShipById(e.SourceId)?.Faction;
        _bound[agent].Unbind();
        _bound.Remove(agent);
        Factions.Lose(agent, by, "combat near the player", physical: true); // the wreck keeps its cargo (TD-081)
    }

    /// <summary>Every warship as it is now; physical ones from where their ship is.</summary>
    public FactionWorldSave? CaptureFactions()
    {
        if (Factions == null) return null;
        foreach (var (agent, pilot) in _bound)
        {
            var v = pilot.Ship.LinearVelocity;
            agent.Sync(Origin.UniverseOf(pilot.Ship), new System.Numerics.Vector3(v.X, v.Y, v.Z));
        }
        return Factions.Capture();
    }

    /// <summary>Restores the factions (ship states deserialized and checked by the caller, by warship id).</summary>
    public void RestoreFactions(FactionWorldSave save, IReadOnlyDictionary<string, Simulation.Ships.ShipState> ships)
    {
        if (Factions == null) return;
        foreach (var p in _bound.Values) p.Unbind();
        _bound.Clear();
        _applied.Clear();
        _warOutside.Clear();
        Factions.Restore(save, w => ships[w.Id]);
        _warOwed = 0;
        ClassifyWarships();
        ApplyOrders();
    }
}
