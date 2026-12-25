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

    /// <summary>What the counter does (TD-085): a self-service terminal does everything; a staffed counter one thing.</summary>
    public enum DeskKind { All, Exchange, Contracts, Services }
    [Export] public DeskKind Desk { get; set; } = DeskKind.All;
    /// <summary>A staffed counter: the layout point its clerk stands at ("" for self-service).</summary>
    [Export] public string Post { get; set; } = "";
    /// <summary>Someone is behind the counter (kept by the station's crew simulation; self-service is always open).</summary>
    public bool Staffed { get; set; } = true;
    string _prompt = "Use trade terminal";

    public TradeTerminal() => Prompt = _prompt;

    public override void _Ready()
    {
        _prompt = Desk switch
        {
            DeskKind.Exchange => "Trade at the commodity exchange",
            DeskKind.Contracts => "Ask for contracts",
            DeskKind.Services => "Order ship services",
            _ => _prompt,
        };
    }

    public override void _Process(double delta) => Prompt = Staffed ? _prompt : "Counter closed: nobody on duty";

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
        if (!Staffed) return;
        if (GetTree().GetFirstNodeInGroup(PanelGroup) is Presentation.HUD.TradePanel panel) panel.Open(this, player);
    }
}
