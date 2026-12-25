using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A station's trade terminal: interact to open the trading screen for this station's market. Cargo moves to and from
/// the ship docked at <see cref="Port"/> (goods are physically loaded), so trading needs your ship docked here.
/// </summary>
public partial class TradeTerminal : Interactable
{
    public const string PanelGroup = "trade_panel";

    [Export] public DockingPort Port { get; set; } = null!;

    public TradeTerminal() => Prompt = "Use trade terminal";

    public World.Stations.OrbitalAnchor? Station
    {
        get
        {
            for (var n = GetParent(); n != null; n = n.GetParent())
                if (n is World.Stations.OrbitalAnchor anchor) return anchor;
            return null;
        }
    }

    public Market? Market => Station is { } s && GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) is World.Economy.EconomyWorld eco
        ? eco.Market(s.MarketId) : null;

    public override void Interact(PlayerCharacter player)
    {
        if (GetTree().GetFirstNodeInGroup(PanelGroup) is Presentation.HUD.TradePanel panel) panel.Open(this, player);
    }
}
