using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A station's shipyard kiosk (TD-086): a physical screen on the deck showing the yard's offer (from economy data) and
/// the player's credits. Holding interact for <see cref="HoldSeconds"/> buys it: the new ship is clamped onto
/// <see cref="Port"/> and becomes the player's, and the ship they came in (docked there) joins their fleet with a hired
/// captain (TD-063). Stations whose yard sells nothing say so. One kiosk sells one ship: a showroom is a row of kiosks, so
/// nothing about "which ship is selected" needs sharing in co-op.
/// </summary>
public partial class ShipyardKiosk : Interactable
{
    [Export] public DockingPort Port { get; set; } = null!;
    /// <summary>The ship this kiosk sells (a Data/Ships id); empty = the first in the yard's list.</summary>
    [Export] public string ShipId { get; set; } = "";
    [Export] public float HoldSeconds { get; set; } = 1.5f;
    [Export] public Vector2 ScreenM { get; set; } = new(0.7f, 0.5f);

    float _held;
    double _sinceHold;
    string _note = "";
    int? _seats;
    double _sinceRefresh;
    Texture2D? _logo;
    SubViewport _viewport = null!;
    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };

    World.Stations.OrbitalAnchor? Station
    {
        get
        {
            for (var n = GetParent(); n != null; n = n.GetParent())
                if (n is World.Stations.OrbitalAnchor anchor) return anchor;
            return null;
        }
    }

    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;
    PlayerShipSwap? Swap => GetTree().GetFirstNodeInGroup(PlayerShipSwap.Group) as PlayerShipSwap;
    ShipOffer? Offer => Station is { } s && Economy is { } eco ? eco.Data.Shipyard.FirstOrDefault(o => o.Stations.Contains(s.MarketId) && (ShipId == "" || o.Ship == ShipId)) : null;

    public override void _Ready()
    {
        _viewport = new SubViewport { Size = new Vector2I(560, 400), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        _viewport.AddChild(new Presentation.Cockpit.MfdCanvas { Size = new Vector2(560, 400), Paint = Paint });
        AddChild(_viewport);
        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = ScreenM },
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = _viewport.GetTexture(), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(ScreenM.X + 0.08f, ScreenM.Y + 0.08f, 0.06f) }, Position = new Vector3(0f, 0f, -0.04f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.17f), Metallic = 0.6f, Roughness = 0.5f },
        });
    }

    public override void _Process(double delta)
    {
        _sinceHold += delta;
        if (_sinceHold > 0.2) _held = 0f; // let go: start over
        Prompt = Offer is { } o ? $"Shipyard: hold to buy the {o.Name} ({o.Price:N0} cr)" : "Shipyard: no ships for sale here";
        // A showroom screen for a ship this station's yard doesn't sell (stations share one scene) goes away.
        if (ShipId != "" && Offer == null && Station != null && Economy?.Data != null) { QueueFree(); return; }
        _sinceRefresh += delta;
        if (_sinceRefresh < 0.1 || GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceTo(GlobalPosition) > 25f) return;
        _sinceRefresh = 0;
        _viewport.GetChild<Control>(0).QueueRedraw();
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public override void Hold(PlayerCharacter player, float dt)
    {
        _sinceHold = 0;
        var guest = Networking.Replication.CoopShips.Current is not null ? Networking.Replication.RemotePlayer.Of(player) : null;
        if (Offer == null && guest == null) return;
        _held += dt;
        if (_held < HoldSeconds) return;
        _held = float.NegativeInfinity; // one purchase per hold
        _note = guest == null ? Buy(player, Offer!)
              : Station is { } station ? Networking.Replication.CoopShips.Current!.Trade(guest, station, Offer) : "Yard closed.";
    }

    /// <summary>Buys the offer for the player. Returns what happened (shown on the screen).</summary>
    public string Buy(PlayerCharacter player, ShipOffer offer)
    {
        if (Economy is not { } eco || Station is not { } station || Swap is not { } swap || swap.Hull(offer.Ship) is not { } hull) return "Yard closed.";
        var old = player.OwnShip;
        if (old == hull) return $"You already fly a {hull.State.Definition.Model}.";
        if (Port.Docked != old) return "Dock your ship on this pad to trade it in.";
        if (eco.TradeIn(offer, station.MarketId, old.State.Definition.Id) is not { } captain) return $"Not enough credits ({eco.Account.Credits:N0} of {offer.Price:N0}).";
        hull.ResetToFactory(Port.GlobalTransform);
        Salvage.MoveAll(old.State.Cargo, hull.State.Cargo, eco.Data); // the crew carries the cargo across
        swap.Board(hull);
        hull.LinearVelocity = Port.StationVelocity;
        Port.Toggle(hull);
        return $"Sold. Your {hull.State.Definition.Model} is on the pad; {captain.Name} trades from here.";
    }

    void Paint(Presentation.Cockpit.MfdCanvas c)
    {
        var bg = new Color(0.01f, 0.03f, 0.05f);
        var fg = new Color(0.55f, 0.9f, 1f);
        var dim = new Color(0.55f, 0.9f, 1f, 0.4f);
        c.DrawRect(new Rect2(Vector2.Zero, c.Size), bg);
        void Line(int row, string text, Color color, int size = 22) => c.DrawString(_font, new Vector2(24, 48 + row * 38), text, HorizontalAlignment.Left, -1, size, color);
        Line(0, $"{Station?.DisplayName.ToUpperInvariant() ?? "STATION"} SHIPYARD", fg, 26);
        if (Offer is not { } o) { Line(2, "NO SHIPS FOR SALE HERE", dim); return; }
        var ship = Swap?.Hull(o.Ship);
        Line(2, o.Name.ToUpperInvariant(), fg);
        if (ship?.State?.Definition is { } hull)
        {
            Line(1, hull.Manufacturer.ToUpperInvariant(), dim, 18);
            string logo = $"res://Assets/Branding/Manufacturers/{hull.Manufacturer.Split(' ')[0].ToLowerInvariant()}/logo.png";
            if (_logo == null && ResourceLoader.Exists(logo)) _logo = GD.Load<Texture2D>(logo);
            if (_logo != null) c.DrawTextureRect(_logo, new Rect2(420, 24, 116, 116), false);
            Line(3, $"{hull.Classification}  ·  {hull.Hull.Length:F0} m  ·  {hull.Cabin?.Zones?.Count ?? 1} pressure zones", dim, 18);
            Line(4, $"CREW STATIONS: {_seats ??= ship.FindChildren("*", "", true, false).OfType<PilotSeat>().Count()}", dim, 18);
        }
        Line(5, $"PRICE    {o.Price,10:N0} cr", fg);
        Line(6, $"ACCOUNT  {Economy?.Account.Credits ?? 0,10:N0} cr", (Economy?.Account.Credits ?? 0) >= o.Price ? fg : new Color(1f, 0.68f, 0.25f));
        Line(7, "TRADE-IN: YOUR SHIP JOINS YOUR FLEET WITH A CAPTAIN", dim, 16);
        if (_held > 0f && float.IsFinite(_held)) c.DrawRect(new Rect2(24, 330, 512 * Mathf.Clamp(_held / HoldSeconds, 0f, 1f), 10), fg);
        if (_note != "") Line(8, _note, new Color(1f, 0.85f, 0.45f), 15);
    }
}
