using System.Linq;
using System.Text;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Presentation.Diegetic;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A comms console in the cockpit or at a station (TD-097): a physical screen in the world where the player types an
/// order to a fleet ship, never a screen menu. Tab (or Up/Down) picks the ship, letters/digits type the order,
/// Enter sends it, Esc steps away. The fleet reports back on the same screen and on the MFD/wrist comms page.
/// </summary>
public partial class FleetConsole : Interactable
{
    [Export] public Vector2 SizeM { get; set; } = new(0.7f, 0.45f);

    /// <summary>The player typing at this console now, if any.</summary>
    public PlayerCharacter? User { get; private set; }
    public string Input { get; private set; } = "";
    public string Message { get; private set; } = "";
    public int Selected { get; private set; }
    WorldScreen _screen = null!;
    ulong _engagedFrame;

    World.Economy.EconomyWorld? Eco => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;
    World.Agents.AgentDirector? Agents => GetTree().GetFirstNodeInGroup(World.Agents.AgentDirector.Group) as World.Agents.AgentDirector;
    public WorldScreen Screen => _screen;

    public override void _Ready()
    {
        _screen = new WorldScreen
        {
            Name = "Screen", SizeM = SizeM, Resolution = new Vector2I((int)(SizeM.X * 1000), (int)(SizeM.Y * 1000)),
            Paint = Draw,
        };
        AddChild(_screen);
    }

    public override void _Process(double delta) => Prompt = "Use the fleet comms console";

    public override void Interact(PlayerCharacter player)
    {
        if (User != null) return;
        User = player;
        _engagedFrame = Engine.GetProcessFrames();
        player.InputLocked = true;
        Agents?.SyncFleetAgents();
        ClampSelection();
        _screen.Redraw();
    }

    public void StepAway()
    {
        if (User != null) User.InputLocked = false;
        User = null;
        Input = "";
        _screen.Redraw();
    }

    void ClampSelection()
    {
        int n = Eco?.Fleet.Count() ?? 0;
        if (n == 0) Selected = 0;
        else Selected = ((Selected % n) + n) % n;
    }

    public void CycleShip(int step)
    {
        Selected += step;
        ClampSelection();
        _screen.Redraw();
    }

    /// <summary>Types characters into the console input (also used by tests).</summary>
    public void TypeText(string text)
    {
        foreach (char ch in text)
            if (ch is >= ' ' and <= '~') Input += ch;
        _screen.Redraw();
    }

    /// <summary>Sends the typed line to the selected fleet ship.</summary>
    public string Submit()
    {
        if (Eco is not { } eco) return "Fleet comms offline.";
        var fleet = eco.Fleet.ToList();
        if (fleet.Count == 0) { Message = "No fleet ships. Buy one at a trade terminal (H)."; Input = ""; _screen.Redraw(); return Message; }
        ClampSelection();
        string ship = fleet[Selected].Name;
        string text = Input.Trim();
        if (text.Length == 0) { Message = "Type an order first."; _screen.Redraw(); return Message; }
        Message = eco.IssueFleetOrder(ship, text);
        Input = "";
        _screen.Redraw();
        return Message;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (User == null || e is not InputEventKey { Pressed: true, Echo: false } key || Engine.GetProcessFrames() == _engagedFrame) return;
        if (Press(key)) { GetViewport().SetInputAsHandled(); _screen.Redraw(); }
    }

    /// <summary>One key at the console (also driven by the smoke test). False if it ignores the key.</summary>
    public bool Press(InputEventKey key)
    {
        if (User == null) return false;
        switch (key.Keycode)
        {
            case Key.Escape: StepAway(); return true;
            case Key.Enter or Key.KpEnter: Submit(); return true;
            case Key.Backspace:
                if (Input.Length > 0) Input = Input[..^1];
                return true;
            case Key.Tab or Key.Down: CycleShip(1); return true;
            case Key.Up: CycleShip(-1); return true;
        }
        long unicode = key.Unicode;
        if (unicode is >= 32 and < 127)
        {
            Input += (char)unicode;
            if (Input.Length > 96) Input = Input[..96];
            return true;
        }
        return false;
    }

    void Draw(MfdCanvas c)
    {
        var size = new Vector2(_screen.Resolution.X, _screen.Resolution.Y);
        float k = size.Y / 450f;
        int font = (int)(18 * k);
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.01f, 0.03f, 0.05f));
        c.DrawRect(new Rect2(new Vector2(3, 3), size - new Vector2(6, 6)), WorldScreen.Dim, filled: false, width: 2f);
        float y = 32f * k;
        void Line(string text, Color color)
        {
            c.DrawString(WorldScreen.MonoFont, new Vector2(16f * k, y), text, HorizontalAlignment.Left, size.X - 32f * k, font, color);
            y += font + 6f;
        }
        Line("FLEET COMMS CONSOLE", WorldScreen.Primary);
        var eco = Eco;
        if (eco == null) { Line("OFFLINE", WorldScreen.Warn); return; }
        var fleet = eco.Fleet.ToList();
        ClampSelection();
        Line($"CREDITS {eco.Account.Credits:N0}   FLEET {fleet.Count}", WorldScreen.Dim);
        for (int i = 0; i < fleet.Count && i < 5; i++)
        {
            var a = Agents?.FleetAgentByName(fleet[i].Name);
            string order = a == null || a.Order.Kind == Simulation.Agents.FleetOrderKind.None ? "no orders (trading)" : a.Order.Describe();
            Line($"{(i == Selected ? ">" : " ")} {fleet[i].Name,-16} {order}", i == Selected ? WorldScreen.Primary : WorldScreen.Dim);
        }
        if (fleet.Count > 5) Line($"  ... {fleet.Count - 5} more (Tab to pick)", WorldScreen.Dim);
        y += 6f;
        Line($"> {Input}_", WorldScreen.Primary);
        Line(Message, WorldScreen.Warn);
        if (eco.FleetComms.Length > 0) Line("COMMS " + eco.FleetComms, WorldScreen.Dim);
        y = size.Y - 2 * (font + 6) - 6f;
        Line("TAB ship  ENTER send  ESC leave", WorldScreen.Dim);
        Line("trade route A -> B | mine at field X and sell at Y | escort me | come to my position | dock and wait", WorldScreen.Dim);
    }
}
