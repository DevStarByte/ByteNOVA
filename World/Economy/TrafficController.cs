using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.World.Economy;

/// <summary>
/// Makes trader traffic physical where the player can see it: when a trader arrives at or leaves a station that is near
/// (not parked), a pooled ship flies that leg. Elsewhere traders stay abstract.
/// </summary>
public partial class TrafficController : Node
{
    [Export] public EconomyWorld Economy { get; set; } = null!;
    [Export] public Universe.WorldOrigin Origin { get; set; } = null!;

    public override void _Ready() => Economy.TraderMoved += OnTraderMoved;
    public override void _ExitTree() => Economy.TraderMoved -= OnTraderMoved;

    void OnTraderMoved(Trader trader, string marketId, bool arrived)
    {
        if (Economy.Station(marketId) is not { } station || !station.GetChild<Node3D>(0).Visible) return;
        Launch(station, arrived, trader.Name);
    }

    /// <summary>Fly a traffic leg at a station with a free pooled ship. False if all are busy.</summary>
    public bool Launch(Stations.OrbitalAnchor station, bool arriving, string traderName)
    {
        var pilot = GetChildren().OfType<TrafficPilot>().FirstOrDefault(p => !p.Busy);
        if (pilot == null) return false;
        Origin.Release(pilot.Ship); // an idle pool ship may have been parked far away
        pilot.Fly(station, arriving, traderName);
        return true;
    }

    public System.Collections.Generic.IEnumerable<TrafficPilot> Pilots => GetChildren().OfType<TrafficPilot>();
}
