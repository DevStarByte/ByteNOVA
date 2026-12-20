using System;
using System.Linq;
using ByteNOVA.Core.Config;
using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// Main menu: start the game, adjust settings, quit. Also acts as the boot scene so normal launches show a menu
/// while CLI modes (--smoke-test/--autoplay/--seated/...) go straight into the game scene.
/// </summary>
public partial class MainMenu : Control
{
    Control _main = null!;
    Control _settings = null!;
    VBoxContainer _column = null!;
    SettingsPanel _settingsPanel = null!;
    Button _play = null!;
    Button _settingsButton = null!;
    DirectionalLight3D _sun = null!;
    MeshInstance3D? _planet;

    public override void _Ready()
    {
        GameSettings.Load();
        if (ShouldBootDirectly())
        {
            GetTree().ChangeSceneToFile("res://Scenes/Main.tscn");
            return;
        }

        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Theme = MenuTheme.Shared;

        BuildBackdrop();

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 96);
        margin.AddThemeConstantOverride("margin_right", 96);
        margin.AddThemeConstantOverride("margin_top", 72);
        margin.AddThemeConstantOverride("margin_bottom", 88);
        AddChild(margin);

        _column = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End,
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            CustomMinimumSize = new Vector2(540, 0),
        };
        margin.AddChild(_column);

        _main = BuildMain();
        _settings = BuildSettings();
        _column.AddChild(_main);
        _column.AddChild(_settings);
        ShowMain();
        Sunrise();
    }

    // --- Backdrop: Veyra (where the game starts) as a crescent, lit by Halden, rendered with the game's own shaders.

    static readonly Vector3 SunFinal = new Vector3(-1.5f, 1.35f, -1.5f).Normalized();
    static readonly Vector3 SunStart = new Vector3(0.15f, 0.2f, -1f).Normalized(); // behind the planet: night side only

    void BuildBackdrop()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Presentation/Environment/starfield.gdshader") } },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.01f, 0.012f, 0.016f),
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            GlowEnabled = true,
        };
        AddChild(new WorldEnvironment { Environment = env });

        AddChild(new Camera3D { Position = new Vector3(0, 0, 3.2f), Fov = 45f, Current = true });

        _sun = new DirectionalLight3D { LightColor = new Color(1f, 0.92f, 0.78f), LightEnergy = 3f };
        AddChild(_sun);
        AimSun(SunStart);

        _planet = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 192, Rings = 96 },
            Position = new Vector3(1.55f, -0.85f, 0f),
            Scale = Vector3.One * 1.35f,
            RotationDegrees = new Vector3(18f, 0f, -12f),
        };
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Presentation/Environment/planet.gdshader") };
        mat.SetShaderParameter("base_color", new Color(0.35f, 0.5f, 0.62f)); // Veyra, Data/Systems/halden.json
        mat.SetShaderParameter("seed", 7.0f);
        _planet.MaterialOverride = mat;
        AddChild(_planet);
    }

    void AimSun(Vector3 towardSun) => _sun.LookAtFromPosition(towardSun, Vector3.Zero, Vector3.Up);

    /// <summary>The one opening moment: the terminator sweeps across Veyra, then the menu fades in.</summary>
    void Sunrise()
    {
        _column.Modulate = new Color(1, 1, 1, 0);
        var tw = CreateTween();
        tw.TweenMethod(Callable.From<float>(t => AimSun(SunStart.Slerp(SunFinal, t))), 0f, 1f, 3.2f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(_column, "modulate:a", 1f, 1.2f).SetDelay(1.4f);
    }

    public override void _Process(double delta)
    {
        if (_planet != null) _planet.RotateObjectLocal(Vector3.Up, (float)delta * 0.012f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel") && _settings.Visible)
        {
            GetViewport().SetInputAsHandled();
            _settingsPanel.Sync();
            ShowMain(_settingsButton);
        }
    }

    static bool ShouldBootDirectly()
    {
        var args = OS.GetCmdlineUserArgs();
        return args.Contains("--smoke-test")
            || args.Any(a => a.StartsWith("--autoplay", StringComparison.Ordinal))
            || args.Contains("--seated")
            || args.Contains("--eva")
            || args.Contains("--docked")
            || args.Contains("--breach")
            || args.Any(a => a.StartsWith("--stand=", StringComparison.Ordinal))
            || args.Any(a => a.StartsWith("--view-body=", StringComparison.Ordinal))
            || args.Contains("--dump-mfd");
    }

    Control BuildMain()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);

        box.AddChild(new Label { Text = "ByteNOVA", ThemeTypeVariation = "Title" });
        box.AddChild(new Label { Text = "A hard sci-fi space simulation", ThemeTypeVariation = "Caption" });
        box.AddChild(Spacer(48));

        _play = MenuItem("Play", () => GetTree().ChangeSceneToFile("res://Scenes/Main.tscn"));
        box.AddChild(_play);
        _settingsButton = MenuItem("Settings", ShowSettings);
        box.AddChild(_settingsButton);
        box.AddChild(MenuItem("Quit to desktop", () => GetTree().Quit()));

        box.AddChild(Spacer(40));
        box.AddChild(new Label { Text = "In game, F1 shows the controls and Esc pauses.", ThemeTypeVariation = "Caption" });
        return box;
    }

    Control BuildSettings()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 28);
        box.AddChild(new Label { Text = "Settings", ThemeTypeVariation = "Heading" });
        _settingsPanel = new SettingsPanel();
        box.AddChild(_settingsPanel);
        box.AddChild(MenuItem("Back", () => { _settingsPanel.Sync(); ShowMain(_settingsButton); }));
        box.AddChild(new Label { Text = "Changes apply and save immediately.", ThemeTypeVariation = "Caption" });
        return box;
    }

    void ShowMain(Button? focus = null)
    {
        _main.Visible = true;
        _settings.Visible = false;
        (focus ?? _play).CallDeferred(Control.MethodName.GrabFocus);
    }

    void ShowSettings()
    {
        _main.Visible = false;
        _settings.Visible = true;
        _settingsPanel.FocusFirst();
    }

    static Button MenuItem(string text, Action action)
    {
        var b = new Button { Text = text, ThemeTypeVariation = "MenuItem", Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        b.Pressed += action;
        return b;
    }

    static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };
}
