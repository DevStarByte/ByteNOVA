using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A staffed counter on a station's concourse (TD-085): the commodity exchange, the contracts office or ship services.
/// Its page is drawn on the counter's own screen in the world (a SubViewport on a quad, like the cockpit MFDs), never on
/// the player's screen. F steps up to it (movement held while you deal), keys work the page, F or Esc steps away. It
/// only serves while its clerk stands behind it (<see cref="Staffed"/>, kept by the station's crew); otherwise the
/// screen says CLOSED. Same economy rules as the operations terminal: this is only a physical front-end.
/// Exchange: Up/Down pick, B buy 1 t, V sell 1 t (Shift ×5), H buy a ship with a captain.
/// Contracts: Up/Down pick, B take the job, V hand in deliveries here. Services: B buy the whole service.
/// </summary>
public partial class CounterTerminal : TradeTerminal
{
    public enum DeskKind { Exchange, Contracts, Services }

    [Export] public DeskKind Desk { get; set; }
    /// <summary>The layout point the clerk stands at.</summary>
    [Export] public string Post { get; set; } = "";
    [Export] public Vector2 SizeM { get; set; } = new(0.8f, 0.5f);
    [Export] public Vector2I Resolution { get; set; } = new(800, 500);
    /// <summary>Someone is behind the counter (kept by StationLife).</summary>
    public bool Staffed { get; set; }
    /// <summary>The player dealing at this counter now, if any.</summary>
    public PlayerCharacter? User { get; private set; }
    public string Message { get; private set; } = "";

    static readonly Color Background = new(0.01f, 0.03f, 0.05f);
    static readonly Color Primary = new(0.55f, 0.9f, 1f);
    static readonly Color Dim = new(0.55f, 0.9f, 1f, 0.4f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f);
    const int Font = 20;
    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    SubViewport _viewport = null!;
    MfdCanvas _canvas = null!;
    int _row;
    ulong _engagedFrame;
    double _sinceRefresh = 1;

    World.Economy.EconomyWorld Eco => (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);

    public override void _Ready()
    {
        _viewport = new SubViewport { Size = Resolution, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        _canvas = new MfdCanvas { Size = Resolution, Paint = Draw };
        _viewport.AddChild(_canvas);
        AddChild(_viewport);
        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = SizeM },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture = _viewport.GetTexture() },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(SizeM.X + 0.04f, SizeM.Y + 0.04f, 0.04f) },
            Position = new Vector3(0f, 0f, -0.025f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.085f, 0.09f), Roughness = 0.6f, Metallic = 0.4f },
        });
    }

    string Title => Desk switch { DeskKind.Exchange => "COMMODITY EXCHANGE", DeskKind.Contracts => "CONTRACTS OFFICE", _ => "SHIP SERVICES" };

    public override void _Process(double delta)
    {
        Prompt = !Staffed ? "Counter closed: nobody on duty" : Desk switch
        {
            DeskKind.Exchange => "Trade at the commodity exchange",
            DeskKind.Contracts => "Ask for contracts",
            _ => "Order ship services",
        };
        if (User != null && !Staffed) StepAway("The clerk has gone off shift.");
        _sinceRefresh += delta;
        if (_sinceRefresh < 0.2 || GetViewport().GetCamera3D() is not { } cam || cam.GlobalPosition.DistanceTo(GlobalPosition) > 15f) return;
        _sinceRefresh = 0;
        _canvas.QueueRedraw();
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    public override void Interact(PlayerCharacter player)
    {
        if (!Staffed || User != null) return;
        User = player;
        _engagedFrame = Engine.GetProcessFrames(); // the F that stepped up mustn't also step away
        player.InputLocked = true;
        Message = Port.Docked == player.OwnShip ? "" : "Your ship isn't docked here: nothing can be loaded or serviced.";
        _sinceRefresh = 1;
    }

    void StepAway(string message = "")
    {
        if (User != null) User.InputLocked = false;
        User = null;
        Message = message;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (User == null || e is not InputEventKey { Pressed: true, Echo: false } key || Engine.GetProcessFrames() == _engagedFrame) return;
        if (Press(key.PhysicalKeycode, key.ShiftPressed)) { GetViewport().SetInputAsHandled(); _sinceRefresh = 1; }
    }

    /// <summary>One key at the counter (also driven by the smoke test). False if the counter ignores it.</summary>
    public bool Press(Key key, bool shift = false)
    {
        if (User is not { } player || Market is not { } market || Station is not { } station) return false;
        var eco = Eco;
        int rows = Desk == DeskKind.Exchange ? market.Goods.Count() : eco.Contracts.Offers.Count;
        bool docked = Port.Docked == player.OwnShip;
        var hold = player.OwnShip.State.Cargo;
        switch (key)
        {
            case Key.F or Key.Escape: StepAway(); return true;
            case Key.Up when rows > 0: _row = (_row + rows - 1) % rows; return true;
            case Key.Down when rows > 0: _row = (_row + 1) % rows; return true;
        }
        switch (Desk)
        {
            case DeskKind.Exchange when key is Key.B or Key.V:
                if (!docked) { Message = "Dock your ship here to load or unload cargo."; return true; }
                bool buy = key == Key.B;
                var good = eco.Data.Commodity(market.Goods.ElementAt(_row % rows).Commodity);
                double tonnes = shift ? 5 : 1;
                if (!buy && hold.Tonnes(good.Id) is > 0 and var held) tonnes = System.Math.Min(tonnes, held);
                var result = buy ? Trade.Buy(market, hold, eco.Account, good, tonnes) : Trade.Sell(market, hold, eco.Account, good, tonnes);
                Message = result switch
                {
                    TradeResult.Ok => $"{(buy ? "Bought" : "Sold")} {tonnes:0.###} t of {good.Name.ToLowerInvariant()}.",
                    TradeResult.NotEnoughCredits => "Not enough credits.",
                    TradeResult.NotEnoughSpace => "Not enough room in the hold.",
                    TradeResult.NotEnoughStock => "The station hasn't got that much.",
                    TradeResult.NotInHold => "You haven't got that much aboard.",
                    TradeResult.StationFull => "The station's stores are full.",
                    _ => "Can't trade that here.",
                };
                return true;
            case DeskKind.Exchange when key == Key.H:
                Message = eco.HireTrader(station.MarketId) is { } t
                    ? $"{t.Name} is yours: it trades from here with your credits ({eco.Data.CaptainWagePerHour} cr/h captain's pay)."
                    : $"A ship with a captain costs {eco.Data.FleetShipPrice:N0} cr.";
                return true;
            case DeskKind.Contracts when key == Key.B:
                if (rows > 0 && eco.Contracts.Accept(eco.Contracts.Offers[_row % rows].Id, eco.Now) is { } c) Message = $"Accepted: {c.Describe(eco.Data)}.";
                _row = 0;
                return true;
            case DeskKind.Contracts when key == Key.V:
                if (!docked) { Message = "Dock your ship here to hand in a delivery."; return true; }
                var reputation = ((Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Combat.CombatWorld.WorldGroup)).Reputation;
                var done = eco.Contracts.Deliver(station.MarketId, market, hold, eco.Account, eco.Data, reputation);
                Message = done.Count == 0 ? "Nothing aboard to hand in here." : $"Delivered: paid {done.Sum(d => d.Reward):N0} cr.";
                return true;
            case DeskKind.Services when key == Key.B:
                if (!docked) { Message = "Dock your ship here for service."; return true; }
                var lines = ShipService.Buy(player.OwnShip.State, market, eco.Account, eco.Data).Where(l => l.Cost > 0).ToList();
                Message = lines.Count == 0 ? "Nothing to do, or not enough credits."
                        : $"Serviced for {lines.Sum(l => l.Cost):N0} cr: " + string.Join(", ", lines.Select(l => l.Item.ToLowerInvariant()));
                return true;
        }
        return false;
    }

    void Draw(MfdCanvas c)
    {
        var size = new Vector2(Resolution.X, Resolution.Y);
        c.DrawRect(new Rect2(Vector2.Zero, size), Background);
        c.DrawRect(new Rect2(new Vector2(3, 3), size - new Vector2(6, 6)), Dim, filled: false, width: 2f);
        float y = 36f;
        void Line(string text, Color color) { c.DrawString(_font, new Vector2(18f, y), text, HorizontalAlignment.Left, size.X - 36f, Font, color); y += 26f; }
        Line($"{Station?.DisplayName.ToUpperInvariant()}  {Title}", Primary);
        if (!Staffed) { y += 20f; Line("CLOSED", Warn); Line("Nobody on duty. Opening hours follow the station rota.", Dim); return; }
        if (Market is not { } market || GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) is not World.Economy.EconomyWorld eco) return;
        var ship = (User ?? GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player"))?.OwnShip;
        Line($"CREDITS {eco.Account.Credits:N0}" + (ship != null ? $"   HOLD {ship.State.Cargo.UsedM3:F1} / {ship.State.Cargo.CapacityM3:F0} m³" : ""), Dim);
        y += 6f;
        switch (Desk)
        {
            case DeskKind.Exchange:
                Line($"{"GOOD",-16}{"STOCK t",9}{"BUY",8}{"SELL",8}{"ABOARD",8}", Dim);
                int i = 0;
                foreach (var g in market.Goods)
                {
                    var com = eco.Data.Commodity(g.Commodity);
                    bool sel = User != null && i++ == _row;
                    Line($"{(sel ? ">" : " ")}{com.Name,-15}{market.Stock(com.Id),9:F0}{market.AskPrice(com.Id),8:N0}{market.BidPrice(com.Id),8:N0}{ship?.State.Cargo.Tonnes(com.Id) ?? 0,8:F0}", sel ? Primary : Dim);
                }
                Help("UP/DOWN pick  B buy  V sell  SHIFT x5  H buy a ship  F leave");
                break;
            case DeskKind.Contracts:
                int j = 0;
                foreach (var o in eco.Contracts.Offers)
                {
                    bool sel = User != null && j++ == _row;
                    Line($"{(sel ? ">" : " ")}{o.Describe(eco.Data),-48}{o.Reward,9:N0} cr", sel ? Primary : Dim);
                }
                if (j == 0) Line(" no jobs offered right now", Dim);
                Line("ACCEPTED", Primary);
                foreach (var a in eco.Contracts.Active) Line($" {a.Describe(eco.Data),-48}{System.Math.Max(0, a.UntilS - eco.Now) / 3600,5:0.0} h left", Dim);
                Help("UP/DOWN pick  B take the job  V hand in here  F leave");
                break;
            default:
                if (ship != null && Port.Docked == ship)
                {
                    var quote = ShipService.Quote(ship.State, market, eco.Data);
                    Line(quote.Count == 0 ? "Your ship needs nothing." : $"FULL SERVICE  {quote.Sum(l => l.Cost):N0} cr", Primary);
                    foreach (var l in quote) Line($"  {l.Item,-26}{l.Amount,9:0.##} {l.Unit,-6}{l.Cost,9:N0} cr", Dim);
                }
                else Line("No ship of yours on the pad.", Dim);
                Help("B buy the service  F leave");
                break;
        }

        void Help(string keys)
        {
            y = size.Y - 46f;
            Line(Message, Warn);
            if (User != null) Line(keys, Dim);
        }
    }
}
