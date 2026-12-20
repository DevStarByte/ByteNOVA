using ByteNOVA.Core.Config;
using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// Reusable settings form (used by main menu and pause menu). Writes to <see cref="GameSettings"/>.
/// </summary>
public partial class SettingsPanel : VBoxContainer
{
    HSlider _look = null!;
    Label _lookValue = null!;
    CheckButton _invertY = null!;
    HSlider _volume = null!;
    Label _volumeValue = null!;
    CheckButton _fullscreen = null!;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);

        AddChild(Section("Controls"));
        AddChild(Row("Look sensitivity", out _look, out _lookValue));
        _look.MinValue = GameSettings.MinLookSensitivity;
        _look.MaxValue = GameSettings.MaxLookSensitivity;
        _look.Step = 0.05;
        _look.Value = GameSettings.LookSensitivity;
        _look.ValueChanged += v => { GameSettings.SetLookSensitivity((float)v); _lookValue.Text = $"{v:0.00}x"; GameSettings.Save(); };

        _invertY = Toggle("Invert vertical look");
        _invertY.ButtonPressed = GameSettings.InvertY;
        _invertY.Toggled += on => { GameSettings.SetInvertY(on); GameSettings.Save(); };
        AddChild(_invertY);

        AddChild(Section("Audio"));
        AddChild(Row("Master volume", out _volume, out _volumeValue));
        _volume.MinValue = 0;
        _volume.MaxValue = 1;
        _volume.Step = 0.01;
        _volume.Value = GameSettings.MasterVolume;
        _volume.ValueChanged += v => { GameSettings.SetMasterVolume((float)v); _volumeValue.Text = $"{v * 100:0}%"; GameSettings.Save(); };

        AddChild(Section("Display"));
        _fullscreen = Toggle("Fullscreen");
        _fullscreen.ButtonPressed = GameSettings.Fullscreen;
        _fullscreen.Toggled += on => { GameSettings.SetFullscreen(on); GameSettings.Save(); };
        AddChild(_fullscreen);

        SyncLabels();
    }

    /// <summary>Refresh controls from current settings (after loading or external changes).</summary>
    public void Sync()
    {
        _look.Value = GameSettings.LookSensitivity;
        _invertY.ButtonPressed = GameSettings.InvertY;
        _volume.Value = GameSettings.MasterVolume;
        _fullscreen.ButtonPressed = GameSettings.Fullscreen;
        SyncLabels();
    }

    void SyncLabels()
    {
        _lookValue.Text = $"{_look.Value:0.00}x";
        _volumeValue.Text = $"{_volume.Value * 100:0}%";
    }

    /// <summary>Put keyboard focus on the first control (menus are fully keyboard-driven).</summary>
    public void FocusFirst() => _look.CallDeferred(Control.MethodName.GrabFocus);

    static Label Section(string text) => new()
    {
        Text = text,
        ThemeTypeVariation = "Section",
        CustomMinimumSize = new Vector2(0, 40),
        VerticalAlignment = VerticalAlignment.Bottom,
    };

    // Switch on the right, label on the left, like the slider rows.
    static CheckButton Toggle(string text) => new() { Text = text, CustomMinimumSize = new Vector2(0, 40) };

    static HBoxContainer Row(string label, out HSlider slider, out Label value)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.CustomMinimumSize = new Vector2(0, 40);
        row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) }); // + separation = the buttons' 20px inset
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(220, 0) });
        slider = new HSlider { CustomMinimumSize = new Vector2(200, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(slider);
        value = new Label { CustomMinimumSize = new Vector2(64, 0), HorizontalAlignment = HorizontalAlignment.Right, ThemeTypeVariation = "Readout" };
        row.AddChild(value);
        return row;
    }
}
