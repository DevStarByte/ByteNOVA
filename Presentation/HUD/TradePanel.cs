using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Presentation.HUD;

/// <summary>
/// The trading screen a terminal opens: prices, station stock, your hold and credits. Up/Down pick a good, B buys and
/// V sells 1 t (Shift: 5 t), R buys the docked ship's service (repair, propellant, ammunition, missiles, decoys,
/// extinguisher agent; TD-078), J switches to the job board (TD-080: Up/Down pick, A accepts, D hands in deliveries
/// here), F or Esc closes. Movement is locked while it's open.
/// </summary>
public partial class TradePanel : Control
{
    static readonly Color Primary = new(0.55f, 0.9f, 1f, 0.95f);
    static readonly Color Dim = new(0.55f, 0.9f, 1f, 0.4f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f, 0.95f);
    static readonly Color Panel = new(0.02f, 0.05f, 0.08f, 0.85f);
    const int Font = 17;

    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    TradeTerminal? _terminal;
    PlayerCharacter? _player;
    int _row, _jobRow;
    bool _jobs;
    string _message = "";

    public bool IsOpen => _terminal != null;

    public override void _EnterTree() => AddToGroup(TradeTerminal.PanelGroup);

    public void Open(TradeTerminal terminal, PlayerCharacter player)
    {
        _terminal = terminal;
        _player = player;
        player.InputLocked = true;
        _jobs = terminal.Desk == TradeTerminal.DeskKind.Contracts;
        _message = terminal.Port.Docked == player.OwnShip ? "" : "Dock your ship at this station to load or unload cargo.";
        QueueRedraw();
    }

    void Close()
    {
        if (_player != null) _player.InputLocked = false;
        _terminal = null;
        _player = null;
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_terminal == null || e is not InputEventKey { Pressed: true } key) return;
        var market = _terminal.Market;
        var goods = market?.Goods.ToList();
        double tonnes = key.ShiftPressed ? 5 : 1;
        if (!Allowed(_terminal.Desk, key.PhysicalKeycode)) return;
        if (_jobs && JobKey(key.PhysicalKeycode)) { GetViewport().SetInputAsHandled(); QueueRedraw(); return; }
        switch (key.PhysicalKeycode)
        {
            case Key.J: _jobs = true; break;
            case Key.Up: _row = goods == null ? 0 : (_row + goods.Count - 1) % goods.Count; break;
            case Key.Down: _row = goods == null ? 0 : (_row + 1) % goods.Count; break;
            case Key.B: Do(true, tonnes); break;
            case Key.V: Do(false, tonnes); break;
            case Key.H: Hire(); break;
            case Key.R: Service(); break;
            case Key.F or Key.Escape: Close(); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
        QueueRedraw();
    }

    /// <summary>A staffed counter does its one job (TD-085): the exchange trades, the contracts office runs the board, services serve.</summary>
    static bool Allowed(TradeTerminal.DeskKind desk, Key key) => desk switch
    {
        TradeTerminal.DeskKind.Exchange => key is not (Key.J or Key.R),
        TradeTerminal.DeskKind.Contracts => key != Key.J,
        TradeTerminal.DeskKind.Services => key is Key.R or Key.F or Key.Escape,
        _ => true,
    };

    void Do(bool buy, double tonnes)
    {
        if (_terminal?.Market is not { } market || _player == null) return;
        if (_terminal.Port.Docked != _player.OwnShip) { _message = "Dock your ship at this station to load or unload cargo."; return; }
        var eco = (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);
        var good = eco.Data.Commodity(market.Goods.ElementAt(_row).Commodity);
        var hold = _player.OwnShip.State.Cargo;
        if (!buy && hold.Tonnes(good.Id) is > 0 and var held) tonnes = System.Math.Min(tonnes, held); // mined loads come in part tonnes
        var result = buy ? Trade.Buy(market, hold, eco.Account, good, tonnes) : Trade.Sell(market, hold, eco.Account, good, tonnes);
        _message = result switch
        {
            TradeResult.Ok => $"{(buy ? "Bought" : "Sold")} {tonnes:0.###} t of {good.Name.ToLowerInvariant()}.",
            TradeResult.NotEnoughCredits => "Not enough credits.",
            TradeResult.NotEnoughSpace => "Not enough room in the hold.",
            TradeResult.NotEnoughStock => "The station hasn't got that much.",
            TradeResult.NotInHold => "You haven't got that much aboard.",
            TradeResult.StationFull => "The station's stores are full.",
            _ => "Can't trade that here.",
        };
    }

    void Service()
    {
        if (_terminal?.Market is not { } market || _player == null) return;
        if (_terminal.Port.Docked != _player.OwnShip) { _message = "Dock your ship at this station for service."; return; }
        var eco = (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);
        var done = ShipService.Buy(_player.OwnShip.State, market, eco.Account, eco.Data).Where(l => l.Cost > 0).ToList();
        _message = done.Count == 0 ? "Nothing to do, or not enough credits."
                 : $"Serviced for {done.Sum(l => l.Cost):N0} cr: " + string.Join(", ", done.Select(l => l.Item.ToLowerInvariant()));
    }

    World.Economy.EconomyWorld Eco => (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);

    /// <summary>Job board keys; false for keys it leaves to the panel (F/Esc close).</summary>
    bool JobKey(Key key)
    {
        var eco = Eco;
        var offers = eco.Contracts.Offers;
        switch (key)
        {
            case Key.J: _jobs = false; return true;
            case Key.Up: _jobRow = offers.Count == 0 ? 0 : (_jobRow + offers.Count - 1) % offers.Count; return true;
            case Key.Down: _jobRow = offers.Count == 0 ? 0 : (_jobRow + 1) % offers.Count; return true;
            case Key.A:
                if (_jobRow < offers.Count && eco.Contracts.Accept(offers[_jobRow].Id, eco.Now) is { } c)
                    _message = $"Accepted: {c.Describe(eco.Data)}.";
                _jobRow = 0;
                return true;
            case Key.D:
                if (_terminal?.Market is not { } market || _terminal.Station is not { } station || _player == null) return true;
                if (_terminal.Port.Docked != _player.OwnShip) { _message = "Dock your ship at this station to hand in a delivery."; return true; }
                var done = eco.Contracts.Deliver(station.MarketId, market, _player.OwnShip.State.Cargo, eco.Account, eco.Data, Reputation);
                _message = done.Count == 0 ? "Nothing aboard to hand in here." : $"Delivered: paid {done.Sum(d => d.Reward):N0} cr.";
                return true;
            default: return false;
        }
    }

    Simulation.Factions.Reputation Reputation => ((Gameplay.Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Gameplay.Combat.CombatWorld.WorldGroup)).Reputation;

    void Hire()
    {
        if (_terminal?.Station is not { } station) return;
        var eco = (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);
        _message = eco.HireTrader(station.MarketId) is { } t
            ? $"{t.Name} is yours: it trades from here with your credits ({eco.Data.CaptainWagePerHour} cr/h captain's pay)."
            : $"A ship with a captain costs {eco.Data.FleetShipPrice:N0} cr.";
    }

    public override void _Draw()
    {
        if (_terminal?.Market is not { } market || _player == null) return;
        var eco = (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);
        var hold = _player.OwnShip.State.Cargo;
        var origin = new Vector2(Size.X / 2f - 380f, Size.Y / 2f - 300f);
        DrawRect(new Rect2(origin, new Vector2(760f, 600f)), Panel);
        float y = origin.Y + 34f;
        void Line(string text, Color color) { DrawString(_font, new Vector2(origin.X + 20f, y), text, fontSize: Font, modulate: color); y += 26f; }
        if (_jobs) { DrawJobs(eco, Line); return; }
        Line($"{market.Definition.Name.ToUpperInvariant()}  TRADE", Primary);
        Line($"CREDITS {eco.Account.Credits:N0}   HOLD {hold.UsedM3:F1} / {hold.CapacityM3:F0} m³   CARGO {hold.MassKg / 1000f:F1} t", Primary);
        y += 6f;
        Line($"{"GOOD",-18}{"STOCK t",9}{"BUY cr/t",10}{"SELL cr/t",11}{"ABOARD t",10}", Dim);
        int i = 0;
        foreach (var g in market.Goods)
        {
            var c = eco.Data.Commodity(g.Commodity);
            string row = $"{c.Name,-18}{market.Stock(c.Id),9:F0}{market.AskPrice(c.Id),10:N0}{market.BidPrice(c.Id),11:N0}{hold.Tonnes(c.Id),10:F0}";
            Line((i == _row ? "> " : "  ") + row, i == _row ? Primary : Dim);
            i++;
        }
        foreach (var r in market.Recipes) // what the station makes, and whether it can right now (TD-076)
        {
            string Side(System.Collections.Generic.Dictionary<string, double> goods) => string.Join(" + ", goods.Select(kv => $"{kv.Value:0.##} t {kv.Key}"));
            var status = market.Status(r.Id);
            var color = status == RecipeStatus.Running ? Dim : Warn;
            Line($"PLANT  {r.Name.ToUpperInvariant()}  {market.ActualCyclesPerHour(r.Id):0.#} of {r.CyclesPerHour:0.#} cycles/h  " +
                 (status == RecipeStatus.Running ? "RUNNING" : status == RecipeStatus.Starved ? "SHORT OF INPUT" : "STORE FULL"), color);
            Line($"       each cycle: {Side(r.Inputs)} → {Side(r.Outputs)}", color);
        }
        if (_terminal.Port.Docked == _player.OwnShip) // what this ship's service would cost here
        {
            var quote = ShipService.Quote(_player.OwnShip.State, market, eco.Data);
            Line(quote.Count == 0 ? "SERVICE  nothing needed" : $"SERVICE  R: all of it for {quote.Sum(l => l.Cost):N0} cr", Primary);
            foreach (var l in quote) Line($"  {l.Item,-28}{l.Amount,10:0.##} {l.Unit,-7}{l.Cost,9:N0} cr", Dim);
        }
        y += 8f;
        Line(_message, Warn);
        Line($"FLEET {eco.Fleet.Count()} ship(s)   H: buy a Kestrel and hire a captain to trade for you ({eco.Data.FleetShipPrice:N0} cr)", Dim);
        Line(_terminal.Desk switch
        {
            TradeTerminal.DeskKind.Exchange => "UP/DOWN pick   B buy 1 t   V sell 1 t   SHIFT ×5   H buy a ship   F / ESC close",
            TradeTerminal.DeskKind.Services => "R service   F / ESC close",
            _ => "UP/DOWN pick   B buy 1 t   V sell 1 t   SHIFT ×5   R service   J jobs   F / ESC close",
        }, Dim);
    }

    void DrawJobs(World.Economy.EconomyWorld eco, System.Action<string, Color> line)
    {
        double now = eco.Now;
        string Left(double until) => $"{System.Math.Max(0, until - now) / 3600:0.0} h";
        line($"JOB BOARD   CREDITS {eco.Account.Credits:N0}", Primary);
        int i = 0;
        foreach (var o in eco.Contracts.Offers)
        {
            line($"{(i == _jobRow ? "> " : "  ")}{o.Describe(eco.Data),-52}{o.Reward,9:N0} cr  {o.Issuer}", i == _jobRow ? Primary : Dim);
            i++;
        }
        if (i == 0) line("  no jobs offered right now", Dim);
        line("ACCEPTED", Primary);
        foreach (var c in eco.Contracts.Active) line($"  {c.Describe(eco.Data),-52}{c.Reward,9:N0} cr  {Left(c.UntilS)} left", Dim);
        line(_message, Warn);
        line(_terminal?.Desk == TradeTerminal.DeskKind.Contracts ? "UP/DOWN pick   A accept   D hand in deliveries here   F / ESC close"
                                                                  : "UP/DOWN pick   A accept   D hand in deliveries here   J trade   F / ESC close", Dim);
    }
}
