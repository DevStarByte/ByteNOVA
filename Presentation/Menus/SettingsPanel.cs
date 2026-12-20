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
    CheckBox _invertY = null!;
    HSlider _volume = null!;
    Label _volumeValue = null!;
    CheckBox _fullscreen = null!;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 10);

        AddChild(Title("SETTINGS"));

        AddChild(Row("Look sensitivity", out _look, out _lookValue));
        _look.MinValue = GameSettings.MinLookSensitivity;
        _look.MaxValue = GameSettings.MaxLookSensitivity;
        _look.Step = 0.05;
        _look.Value = GameSettings.LookSensitivity;
        _look.ValueChanged += v => { GameSettings.SetLookSensitivity((float)v); _lookValue.Text = $"{v:0.00}x"; GameSettings.Save(); };

        _invertY = new CheckBox { Text = "Invert Y axis" };
        _invertY.ButtonPressed = GameSettings.InvertY;
        _invertY.Toggled += on => { GameSettings.SetInvertY(on); GameSettings.Save(); };
        AddChild(_invertY);

        AddChild(Row("Master volume", out _volume, out _volumeValue));
        _volume.MinValue = 0;
        _volume.MaxValue = 1;
        _volume.Step = 0.01;
        _volume.Value = GameSettings.MasterVolume;
        _volume.ValueChanged += v => { GameSettings.SetMasterVolume((float)v); _volumeValue.Text = $"{v * 100:0}%"; GameSettings.Save(); };

        _fullscreen = new CheckBox { Text = "Fullscreen" };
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

    static Label Title(string text) => new()
    {
        Text = text,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    static HBoxContainer Row(string label, out HSlider slider, out Label value)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(180, 0) });
        slider = new HSlider { CustomMinimumSize = new Vector2(240, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(slider);
        value = new Label { CustomMinimumSize = new Vector2(56, 0), HorizontalAlignment = HorizontalAlignment.Right };
        row.AddChild(value);
        return row;
    }
}
