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

        var bg = new ColorRect { Color = new Color(0.03f, 0.04f, 0.06f, 1f) };
        bg.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        // subtle star-like speckles
        var stars = new ColorRect { Color = new Color(0.06f, 0.08f, 0.12f, 1f) };
        stars.SetAnchorsPreset(LayoutPreset.FullRect);
        stars.MouseFilter = MouseFilterEnum.Ignore;
        bg.AddChild(stars);

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 36);
        margin.AddThemeConstantOverride("margin_right", 36);
        margin.AddThemeConstantOverride("margin_top", 30);
        margin.AddThemeConstantOverride("margin_bottom", 30);
        panel.AddChild(margin);

        var stack = new VBoxContainer();
        stack.AddThemeConstantOverride("separation", 14);
        margin.AddChild(stack);

        _main = BuildMain();
        _settings = BuildSettings();
        stack.AddChild(_main);
        stack.AddChild(_settings);
        ShowMain();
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
        box.AddThemeConstantOverride("separation", 10);

        box.AddChild(new Label
        {
            Text = "BYTENOVA",
            HorizontalAlignment = HorizontalAlignment.Center,
            ThemeTypeVariation = "HeaderLarge",
        });
        box.AddChild(new Label
        {
            Text = "A hard sci-fi space simulation",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.65f, 0.78f, 0.9f, 0.9f),
        });
        box.AddChild(Spacer(14));

        var play = MakeButton("Play");
        play.Pressed += () => GetTree().ChangeSceneToFile("res://Scenes/Main.tscn");
        box.AddChild(play);

        var settings = MakeButton("Settings");
        settings.Pressed += ShowSettings;
        box.AddChild(settings);

        var quit = MakeButton("Quit");
        quit.Pressed += () => GetTree().Quit();
        box.AddChild(quit);

        box.AddChild(Spacer(10));
        box.AddChild(new Label
        {
            Text = "WASD move  ·  Mouse look  ·  F interact  ·  Esc pause",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.7f, 0.8f, 0.9f, 0.65f),
            AutowrapMode = TextServer.AutowrapMode.Word,
        });
        return box;
    }

    Control BuildSettings()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        var panel = new SettingsPanel();
        box.AddChild(panel);
        var back = MakeButton("Back");
        back.Pressed += () => { panel.Sync(); ShowMain(); };
        box.AddChild(back);
        return box;
    }

    void ShowMain() { _main.Visible = true; _settings.Visible = false; }
    void ShowSettings() { _main.Visible = false; _settings.Visible = true; }

    static Button MakeButton(string text) => new() { Text = text, CustomMinimumSize = new Vector2(0, 42) };
    static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };
}
