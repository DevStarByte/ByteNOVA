using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Presentation.Diegetic;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A station terminal whose page is drawn on its own screen in the world (TD-085, TD-089): never on the player's screen.
/// F steps up to it (movement held while you deal), keys work the page, F or Esc steps away. Cargo moves to and from the
/// ship docked at <see cref="Port"/>, so trading needs your ship docked here. A self-service terminal (the operations
/// room's, <see cref="DeskKind.All"/>) does everything: J turns between market, job board and service. A staffed counter
/// on the concourse does one thing and serves only while its clerk stands at <see cref="Post"/> (<see cref="Staffed"/>,
/// kept by StationLife); otherwise the screen says CLOSED.
/// Market: Up/Down pick, B buy 1 t, V sell 1 t (Shift ×5), H buy a ship with a captain. Jobs: Up/Down pick, B take the
/// job, V hand in deliveries here. Service: B (or R anywhere at a self-service terminal) buys the whole service.
/// </summary>
public partial class TradeTerminal : Interactable
{
    public enum DeskKind { All, Exchange, Contracts, Services }
    public enum PageKind { Market, Jobs, Service, Build }

    [Export] public DockingPort Port { get; set; } = null!;
    [Export] public DeskKind Desk { get; set; }
    /// <summary>The layout point a counter's clerk stands at ("" for self-service).</summary>
    [Export] public string Post { get; set; } = "";
    [Export] public Vector2 SizeM { get; set; } = new(0.8f, 0.5f);
    /// <summary>Someone is behind the counter (self-service terminals always serve).</summary>
    public bool Staffed { get; set; } = true;
    /// <summary>The player dealing here now, if any.</summary>
    public PlayerCharacter? User { get; private set; }
    public string Message { get; private set; } = "";
    public PageKind Page { get; private set; }

    WorldScreen _screen = null!;
    int _row;
    ulong _engagedFrame;

    public WorldScreen Screen => _screen;

    public World.Stations.OrbitalAnchor? Station
    {
        get
        {
            for (var n = GetParent(); n != null; n = n.GetParent())
                if (n is World.Stations.OrbitalAnchor anchor) return anchor;
            return null;
        }
    }

    World.Economy.EconomyWorld? Eco => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;
    public Market? Market => Station is { } s && Eco is { } eco ? eco.Market(s.MarketId) : null;
    World.Stations.StationConstructionWorld? Build => GetTree().GetFirstNodeInGroup(World.Stations.StationConstructionWorld.Group) as World.Stations.StationConstructionWorld;

    public override void _Ready()
    {
        Page = Desk switch { DeskKind.Contracts => PageKind.Jobs, DeskKind.Services => PageKind.Service, _ => PageKind.Market };
        _screen = new WorldScreen { Name = "Screen", SizeM = SizeM, Resolution = new Vector2I((int)(SizeM.X * 1000), (int)(SizeM.Y * 1000)), Paint = Draw };
        AddChild(_screen);
    }

    string Title => Desk switch
    {
        DeskKind.Exchange => "COMMODITY EXCHANGE",
        DeskKind.Contracts => "CONTRACTS OFFICE",
        DeskKind.Services => "SHIP SERVICES",
        _ => Page switch { PageKind.Jobs => "JOB BOARD", PageKind.Service => "SHIP SERVICE", PageKind.Build => "STATION CONSTRUCTION", _ => "TRADE" },
    };

    public override void _Process(double delta)
    {
        Prompt = !Staffed ? "Counter closed: nobody on duty" : Desk switch
        {
            DeskKind.Exchange => "Trade at the commodity exchange",
            DeskKind.Contracts => "Ask for contracts",
            DeskKind.Services => "Order ship services",
            _ => "Use trade terminal",
        };
        if (User != null && !Staffed) StepAway("The clerk has gone off shift.");
    }

    public override void Interact(PlayerCharacter player)
    {
        if (!Staffed || User != null) return;
        if (!player.Controls.IsLocal) return; // shortcut: its keys are the host's keyboard; route a co-op player's keys and account here when clients are to trade
        User = player;
        _engagedFrame = Engine.GetProcessFrames(); // the F that stepped up mustn't also step away
        player.InputLocked = true;
        Message = Port.Docked == player.OwnShip ? "" : "Your ship isn't docked here: nothing can be loaded or serviced.";
        _screen.Redraw();
    }

    void StepAway(string message = "")
    {
        if (User != null) User.InputLocked = false;
        User = null;
        Message = message;
        _screen.Redraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (User == null || e is not InputEventKey { Pressed: true, Echo: false } key || Engine.GetProcessFrames() == _engagedFrame) return;
        if (Press(key.PhysicalKeycode, key.ShiftPressed)) { GetViewport().SetInputAsHandled(); _screen.Redraw(); }
    }

    /// <summary>One key at the terminal (also driven by the smoke test). False if it ignores the key.</summary>
    public bool Press(Key key, bool shift = false)
    {
        if (User is not { } player || Market is not { } market || Station is not { } station || Eco is not { } eco) return false;
        int rows = Page == PageKind.Market ? market.Goods.Count() : Page == PageKind.Jobs ? eco.Contracts.Offers.Count
                   : Page == PageKind.Build && Build is { Catalog: not null } b0 ? b0.Catalog.Count : 0;
        bool docked = Port.Docked == player.OwnShip;
        var hold = player.OwnShip.State.Cargo;
        switch (key)
        {
            case Key.F or Key.Escape: StepAway(); return true;
            case Key.Up when rows > 0: _row = (_row + rows - 1) % rows; return true;
            case Key.Down when rows > 0: _row = (_row + 1) % rows; return true;
            case Key.J when Desk == DeskKind.All: Page = (PageKind)(((int)Page + 1) % 4); _row = 0; return true;
            case Key.R when Desk == DeskKind.All: return Service();
        }
        switch (Page)
        {
            case PageKind.Market when key is Key.B or Key.V:
                if (!docked) { Message = "Dock your ship here to load or unload cargo."; return true; }
                bool buy = key == Key.B;
                var good = eco.Data.Commodity(market.Goods.ElementAt(_row % rows).Commodity);
                double tonnes = shift ? 5 : 1;
                if (!buy && hold.Tonnes(good.Id) is > 0 and var held) tonnes = System.Math.Min(tonnes, held); // mined loads come in part tonnes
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
            case PageKind.Market when key == Key.H:
                Message = eco.HireTrader(station.MarketId) is { } t
                    ? $"{t.Name} is yours: it trades from here with your credits ({eco.Data.CaptainWagePerHour} cr/h captain's pay)."
                    : $"A ship with a captain costs {eco.Data.FleetShipPrice:N0} cr.";
                return true;
            case PageKind.Jobs when key == Key.B:
                if (rows > 0 && eco.Contracts.Accept(eco.Contracts.Offers[_row % rows].Id, eco.Now) is { } c) Message = $"Accepted: {c.Describe(eco.Data)}.";
                _row = 0;
                return true;
            case PageKind.Jobs when key == Key.V:
                if (!docked) { Message = "Dock your ship here to hand in a delivery."; return true; }
                var reputation = ((Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Combat.CombatWorld.WorldGroup)).Reputation;
                var done = eco.Contracts.Deliver(station.MarketId, market, hold, eco.Account, eco.Data, reputation);
                Message = done.Count == 0 ? "Nothing aboard to hand in here." : $"Delivered: paid {done.Sum(d => d.Reward):N0} cr.";
                return true;
            case PageKind.Service when key is Key.B or Key.R:
                return Service();
        }
        if (Page == PageKind.Build && Build is { Catalog: not null } builder && builder.Catalog.Count > 0)
        {
            int count = builder.Catalog.Count;
            switch (key)
            {
                case Key.Left: builder.CycleOrbit(-1); Message = $"Orbit: {builder.OrbitDescription}."; return true;
                case Key.Right: builder.CycleOrbit(1); Message = $"Orbit: {builder.OrbitDescription}."; return true;
                case Key.B:
                    builder.BuyKit(builder.Catalog.Modules[_row % count].Id, out string bought);
                    Message = bought;
                    return true;
                case Key.V:
                    builder.InstallModule(station.MarketId, builder.Catalog.Modules[_row % count].Id, out string installed);
                    Message = installed;
                    return true;
            }
        }
        return false;

        bool Service()
        {
            if (!docked) { Message = "Dock your ship here for service."; return true; }
            var lines = ShipService.Buy(player.OwnShip.State, market, eco.Account, eco.Data).Where(l => l.Cost > 0).ToList();
            Message = lines.Count == 0 ? "Nothing to do, or not enough credits."
                    : $"Serviced for {lines.Sum(l => l.Cost):N0} cr: " + string.Join(", ", lines.Select(l => l.Item.ToLowerInvariant()));
            return true;
        }
    }

    void Draw(MfdCanvas c)
    {
        var size = new Vector2(_screen.Resolution.X, _screen.Resolution.Y);
        float k = size.Y / 500f; // type scales with the screen
        int font = (int)(20 * k);
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.01f, 0.03f, 0.05f));
        c.DrawRect(new Rect2(new Vector2(3, 3), size - new Vector2(6, 6)), WorldScreen.Dim, filled: false, width: 2f);
        float y = 36f * k;
        void Line(string text, Color color) { c.DrawString(WorldScreen.MonoFont, new Vector2(18f * k, y), text, HorizontalAlignment.Left, size.X - 36f * k, font, color); y += font + 6; }
        Line($"{Station?.DisplayName.ToUpperInvariant()}  {Title}", WorldScreen.Primary);
        if (!Staffed) { y += 20f; Line("CLOSED", WorldScreen.Warn); Line("Nobody on duty. Opening hours follow the station rota.", WorldScreen.Dim); return; }
        if (Market is not { } market || Eco is not { } eco) return;
        var builder = Build;
        var ship = (User ?? GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player"))?.OwnShip;
        Line($"CREDITS {eco.Account.Credits:N0}" + (ship != null ? $"   HOLD {ship.State.Cargo.UsedM3:F1} / {ship.State.Cargo.CapacityM3:F0} m³" : ""), WorldScreen.Dim);
        y += 6f;
        string keys = Desk == DeskKind.All ? "  J next page  R service" : "";
        switch (Page)
        {
            case PageKind.Market:
                Line($"{"GOOD",-16}{"STOCK t",9}{"BUY",8}{"SELL",8}{"ABOARD",8}", WorldScreen.Dim);
                int i = 0;
                foreach (var g in market.Goods)
                {
                    var com = eco.Data.Commodity(g.Commodity);
                    bool sel = User != null && i++ == _row;
                    Line($"{(sel ? ">" : " ")}{com.Name,-15}{market.Stock(com.Id),9:F0}{market.AskPrice(com.Id),8:N0}{market.BidPrice(com.Id),8:N0}{ship?.State.Cargo.Tonnes(com.Id) ?? 0,8:F0}",
                         sel ? WorldScreen.Primary : WorldScreen.Dim);
                }
                foreach (var r in market.Recipes) // what the station makes, and whether it can right now (TD-076)
                {
                    var status = market.Status(r.Id);
                    Line($" PLANT {r.Name.ToUpperInvariant()} {market.ActualCyclesPerHour(r.Id):0.#}/{r.CyclesPerHour:0.#} per h  " +
                         (status == RecipeStatus.Running ? "RUNNING" : status == RecipeStatus.Starved ? "SHORT OF INPUT" : "STORE FULL"),
                         status == RecipeStatus.Running ? WorldScreen.Dim : WorldScreen.Warn);
                }
                Help("UP/DOWN pick  B buy  V sell  SHIFT x5  H buy a ship  F leave" + keys);
                break;
            case PageKind.Jobs:
                int j = 0;
                foreach (var o in eco.Contracts.Offers)
                {
                    bool sel = User != null && j++ == _row;
                    Line($"{(sel ? ">" : " ")}{o.Describe(eco.Data),-48}{o.Reward,9:N0} cr", sel ? WorldScreen.Primary : WorldScreen.Dim);
                }
                if (j == 0) Line(" no jobs offered right now", WorldScreen.Dim);
                Line("ACCEPTED", WorldScreen.Primary);
                foreach (var a in eco.Contracts.Active) Line($" {a.Describe(eco.Data),-48}{System.Math.Max(0, a.UntilS - eco.Now) / 3600,5:0.0} h left", WorldScreen.Dim);
                Help("UP/DOWN pick  B take the job  V hand in here  F leave" + keys);
                break;
            case PageKind.Build:
                if (builder is not { Catalog: not null, Program: not null })
                {
                    Line("Construction data is not loaded.", WorldScreen.Dim);
                    break;
                }
                Line($"ORBIT  {builder.OrbitDescription.ToUpperInvariant()}   (LEFT/RIGHT change)", WorldScreen.Primary);
                Line($"{"MODULE",-24}{"KIT",8}{"BUILD",10}  MATERIALS", WorldScreen.Dim);
                var site = builder.SiteByMarket(Station?.MarketId ?? "") ?? builder.Program.Sites.FirstOrDefault();
                int b = 0;
                foreach (var mod in builder.Catalog.Modules)
                {
                    bool sel = User != null && b++ == _row;
                    var state = site?.FindModule(mod.Id);
                    string status = state switch
                    {
                        { Phase: Simulation.Stations.StationBuildPhase.Built } => "BUILT",
                        { Phase: Simulation.Stations.StationBuildPhase.Building } => $"BUILDING {state.RemainingS / 60:0.#} min",
                        { Phase: Simulation.Stations.StationBuildPhase.AwaitingMaterials } => "NEEDS MATERIALS",
                        _ when builder.Program.KitsOf(mod.Id) > 0 => "KIT HELD",
                        _ => "",
                    };
                    string mats = Simulation.Stations.StationProgram.DescribeMaterials(mod);
                    Line($"{(sel ? ">" : " ")}{mod.Name,-23}{mod.KitPrice,8:N0}{mod.BuildSeconds / 60,7:0} min  {mats,-22}{status}", sel ? WorldScreen.Primary : WorldScreen.Dim);
                }
                if (site != null && builder.Economy.Market(site.MarketId) is { } siteMarket)
                    Line($"{site.Name.ToUpperInvariant()}  {site.BodyId} {site.OrbitRadiusM / 1000:0} km  METAL {siteMarket.Stock("metal"):0.#} t  ELECTRONICS {siteMarket.Stock("electronics"):0.#} t", WorldScreen.Primary);
                else Line("No station yet: buy a core kit, fly to the chosen orbit and press P in the cockpit.", WorldScreen.Dim);
                Help("UP/DOWN pick  LEFT/RIGHT orbit  B buy kit  V install here  F leave" + keys);
                break;
            default:
                if (ship != null && Port.Docked == ship)
                {
                    var quote = ShipService.Quote(ship.State, market, eco.Data);
                    Line(quote.Count == 0 ? "Your ship needs nothing." : $"FULL SERVICE  {quote.Sum(l => l.Cost):N0} cr", WorldScreen.Primary);
                    foreach (var l in quote) Line($"  {l.Item,-26}{l.Amount,9:0.##} {l.Unit,-6}{l.Cost,9:N0} cr", WorldScreen.Dim);
                }
                else Line("No ship of yours on the pad.", WorldScreen.Dim);
                Help("B buy the service  F leave" + keys);
                break;
        }

        void Help(string help)
        {
            y = size.Y - 2 * (font + 6) - 8f;
            Line(Message, WorldScreen.Warn);
            if (User != null) Line(help, WorldScreen.Dim);
        }
    }
}
