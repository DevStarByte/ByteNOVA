using ByteNOVA.Core.Config;
using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// In-game pause menu (Esc). Pauses the scene tree so simulation and AI stop, shows Resume/Settings/Quit,
/// and restores mouse capture on resume. Settings are applied immediately and saved to disk.
/// </summary>
public partial class PauseMenu : Control
{
    [Export] public NodePath TradePanelPath { get; set; } = new("../TradePanel");

    Control _main = null!;
    Control _settings = null!;
    Button _resume = null!;
    bool _paused;

    public bool IsPaused => _paused;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always; // still runs while the tree is paused
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Theme = MenuTheme.Shared;

        var dim = new ColorRect
        {
            Color = new Color(0.01f, 0.02f, 0.03f, 0.72f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        center.AddChild(panel);

        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 14);
        panel.AddChild(stack);

        _main = BuildMain();
        _settings = BuildSettings();
        stack.AddChild(_main);
        stack.AddChild(_settings);
        ShowMain();
    }

    Control BuildMain()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        box.AddChild(new Label { Text = "Paused", ThemeTypeVariation = "Heading" });
        box.AddChild(Spacer(8));

        _resume = Button("Resume", Resume);
        box.AddChild(_resume);
        box.AddChild(Button("Settings", ShowSettings));
        box.AddChild(Button("Save ship (F5)", SaveShip));
        box.AddChild(Button("Quit to main menu", QuitToMenu));
        box.AddChild(Button("Quit to desktop", QuitDesktop));

        box.AddChild(Spacer(8));
        box.AddChild(new Label { Text = "Esc resumes. Settings save automatically.", ThemeTypeVariation = "Caption" });
        return box;
    }

    Control BuildSettings()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 20);
        box.AddChild(new Label { Text = "Settings", ThemeTypeVariation = "Heading" });
        var panel = new SettingsPanel();
        box.AddChild(panel);
        box.AddChild(Button("Back", () => { panel.Sync(); ShowMain(); }));
        return box;
    }

    static Button Button(string text, System.Action action)
    {
        var b = new Button { Text = text, Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        b.Pressed += action;
        return b;
    }

    static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("ui_cancel")) return;
        if (TradePanelOpen()) return; // trade terminal owns Esc while open

        GetViewport().SetInputAsHandled();
        if (_paused) Resume();
        else Pause();
    }

    bool TradePanelOpen()
    {
        var node = GetNodeOrNull(TradePanelPath);
        return node is Presentation.HUD.TradePanel { IsOpen: true };
    }

    void Pause()
    {
        _paused = true;
        GetTree().Paused = true;
        Visible = true;
        ShowMain();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    void Resume()
    {
        _paused = false;
        Visible = false;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    void ShowMain()
    {
        _main.Visible = true;
        _settings.Visible = false;
        _resume.CallDeferred(Control.MethodName.GrabFocus);
    }

    void ShowSettings()
    {
        _main.Visible = false;
        _settings.Visible = true;
    }

    void SaveShip()
    {
        // Reuse the existing F5 action path by emitting a key event-equivalent save via the node.
        var saver = GetNodeOrNull<ByteNOVA.Gameplay.Ships.ShipQuickSave>("../../ShipQuickSave");
        if (saver == null) return;
        string path = ProjectSettings.GlobalizePath(saver.SavePath);
        try
        {
            ByteNOVA.Simulation.Ships.ShipSave.WriteAtomic(path, ByteNOVA.Simulation.Ships.ShipSave.Serialize(saver.Ship.State));
            GD.Print($"[save] ship saved to {path}");
        }
        catch (System.Exception ex)
        {
            GD.PushWarning($"[save] {ex.Message}");
        }
    }

    void QuitToMenu()
    {
        _paused = false;
        GetTree().Paused = false;
        GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
    }

    void QuitDesktop()
    {
        GetTree().Paused = false;
        GetTree().Quit();
    }
}
