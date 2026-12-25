using System.Linq;
using ByteNOVA.Core.Bootstrap;
using ByteNOVA.Gameplay.Characters;
using ByteNOVA.Gameplay.Player;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>
/// The suit's wrist device (TD-089): raise your arm (Tab) to read it, lower it again (Tab); the mouse wheel turns the
/// page while it's up. Pages: STATUS (credits, the hold, the ship, your record), CONTRACTS (accepted jobs, time left),
/// COMMS (the last radio call) and MANUAL (the suit's control reference for what you're doing now).
/// </summary>
public partial class WristDevice : Node
{
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public PlayerRespawn Respawn { get; set; } = null!;
    [Export] public World.Economy.EconomyWorld Economy { get; set; } = null!;
    [Export] public World.Economy.TrafficController? Traffic { get; set; }

    public enum PageKind { Status, Contracts, Comms, Manual }
    public PageKind Page { get; set; }

    ISuitMounts _mounts = null!;
    WorldScreen _screen = null!;
    bool _up;

    public WorldScreen Screen => _screen;
    public bool Raised => _mounts.WristRaised > 0.5f;

    public override void _Ready()
    {
        _mounts = SuitMounts.For(Player);
        _screen = new WorldScreen
        {
            Name = "WristScreen", SizeM = new Vector2(0.09f, 0.06f), Resolution = new Vector2I(480, 320), RefreshS = 0.25f, ActiveDistanceM = 1.5f,
            RotationDegrees = new Vector3(-90f, 0f, 0f), // face out of the forearm (+Y)
            Position = new Vector3(0f, 0.004f, 0f), // proud of the housing's face
            Paint = Draw, VisualLayers = _mounts.Layers,
        };
        _mounts.Wrist.AddChild(_screen);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Player.InputLocked || GetTree().Paused) return;
        if (e.IsActionPressed("wrist")) Raise(!_up);
        else if (_up && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown or MouseButton.WheelUp } wheel)
            Turn(wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
        else return;
        _screen.Redraw();
    }

    const int ManualLines = 12;
    int _manualFrom;

    /// <summary>Next (+1) or previous (-1) page; the manual takes as many pages as it needs.</summary>
    public void Turn(int step)
    {
        if (Page == PageKind.Manual && _manualFrom + step * ManualLines is var from && from >= 0 && from < Help.Length) { _manualFrom = from; return; }
        Page = (PageKind)(((int)Page + step + 4) % 4);
        _manualFrom = step < 0 && Page == PageKind.Manual ? (Help.Length - 1) / ManualLines * ManualLines : 0;
    }

    (string Binding, string Description)[] Help => Player.State switch
    {
        PlayerCharacter.Mode.Seated => InputBindings.FlightHelp,
        PlayerCharacter.Mode.Eva => InputBindings.EvaHelp,
        _ => InputBindings.OnFootHelp,
    };

    public void Raise(bool up)
    {
        _up = up && HasDevice;
        _mounts.RaiseWrist(_up);
    }

    /// <summary>The worn suit has a wrist device (TD-088: the armoured suit doesn't); without one there is nothing to raise.</summary>
    bool HasDevice => Player.Body?.WristDevice ?? true;

    public override void _Process(double delta)
    {
        _screen.Visible = HasDevice && _mounts.WristRaised > 0.05f;
        if (WheelHere) _screen.Redraw(); // the pointer moves every frame
    }

    /// <summary>The emote wheel shows here when the suit has no visor display (TD-094).</summary>
    bool WheelHere => Player.Body?.Emotes is { Open: true, Surface: EmoteController.WheelSurface.Wrist };

    void Draw(Cockpit.MfdCanvas c)
    {
        var size = new Vector2(_screen.Resolution.X, _screen.Resolution.Y);
        c.DrawRect(new Rect2(Vector2.Zero, size), new Color(0.01f, 0.03f, 0.05f));
        if (WheelHere) { EmoteWheelArt.Draw(c, size / 2f, size.Y * 0.46f, Player.Body!.Emotes, 18); return; }
        string[] tabs = { "STATUS", "JOBS", "COMMS", "MANUAL" };
        for (int i = 0; i < 4; i++)
            WorldScreen.Text(c, new Vector2(10 + i * 118, 26), tabs[i], i == (int)Page ? WorldScreen.Primary : WorldScreen.Dim, 18);
        c.DrawLine(new Vector2(8, 36), new Vector2(size.X - 8, 36), WorldScreen.Dim, 1f);
        var at = new Vector2(12, 62);
        var eco = Economy;
        switch (Page)
        {
            case PageKind.Status:
                var ship = Player.OwnShip.State;
                var hold = ship.Cargo;
                var lines = new System.Collections.Generic.List<(string, Color)>
                {
                    ($"CREDITS  {eco.Account.Credits:N0}", eco.Account.Credits < 0 ? WorldScreen.Warn : WorldScreen.Primary),
                    ($"SHIP     {ship.Definition.Model.ToUpperInvariant()}  HULL {ship.HullHealth * 100f:F0} %", WorldScreen.Primary),
                    ($"HOLD     {hold.UsedM3:F1}/{hold.CapacityM3:F0} m³  {hold.MassKg / 1000f:F1} t", WorldScreen.Primary),
                };
                lines.AddRange(hold.Goods.Select(g => ($"  {g,-12}{hold.Tonnes(g),8:0.##} t", WorldScreen.Dim)));
                lines.Add(($"RECORD   KILLS {Respawn.Kills}  DEATHS {Respawn.Deaths}  FLEET {eco.Fleet.Count()}", WorldScreen.Dim));
                WorldScreen.Lines(c, at, lines, 17);
                break;
            case PageKind.Contracts:
                if (eco.Contracts.Active.Count == 0) WorldScreen.Text(c, at, "No accepted contracts.", WorldScreen.Dim, 17);
                WorldScreen.Lines(c, at, eco.Contracts.Active.Select(k =>
                    ($"{k.Describe(eco.Data)}  {k.Reward:N0} cr  {System.Math.Max(0, k.UntilS - eco.Now) / 3600:0.0} h", WorldScreen.Primary)), 16);
                break;
            case PageKind.Comms:
                var fleetLines = new System.Collections.Generic.List<string>();
                if (eco.FleetComms.Length > 0 && eco.FleetCommsAge < 600) fleetLines.Add($"FLEET: {eco.FleetComms}");
                if (Traffic is { Comms.Length: > 0 } && Traffic.CommsAge < 600) fleetLines.Add($"RADIO: {Traffic.Comms}");
                string comms = fleetLines.Count == 0 ? "Nothing on the radio." : string.Join("\n", fleetLines);
                c.DrawMultilineString(WorldScreen.MonoFont, at, comms, HorizontalAlignment.Left, size.X - 24, 15, -1, WorldScreen.Primary);
                break;
            default:
                var help = Help;
                int from = System.Math.Min(_manualFrom, (help.Length - 1) / ManualLines * ManualLines);
                c.DrawString(WorldScreen.MonoFont, new Vector2(size.X - 70, 26), $"{from / ManualLines + 1}/{(help.Length - 1) / ManualLines + 1}", HorizontalAlignment.Left, -1, 14, WorldScreen.Dim);
                foreach (var (binding, text) in help.Skip(from).Take(ManualLines))
                {
                    c.DrawString(WorldScreen.MonoFont, at, $"{binding,-13}{text}", HorizontalAlignment.Left, size.X - 20, 13, WorldScreen.Primary);
                    at.Y += 20;
                }
                break;
        }
    }
}
