using Godot;

namespace ByteNOVA.Core.Config;

/// <summary>
/// Player settings persisted to user://settings.cfg. Applied on load and when changed from the menus.
/// Static so gameplay nodes can read values without scene wiring; the menu owns the UI.
/// </summary>
public static class GameSettings
{
    const string Path = "user://settings.cfg";
    const string Section = "settings";

    public const float MinLookSensitivity = 0.2f;
    public const float MaxLookSensitivity = 2.0f;
    public const float DefaultLookSensitivity = 1.0f;

    /// <summary>Discord application (Rich Presence, invites; TD-090). Its art assets are uploaded under this app.</summary>
    public const string DiscordAppId = "1586023305259917356";

    /// <summary>Multiplier applied on top of each controller's own look sensitivity.</summary>
    public static float LookSensitivity { get; private set; } = DefaultLookSensitivity;
    public static bool InvertY { get; private set; }
    /// <summary>Master bus volume in linear units 0..1.</summary>
    public static float MasterVolume { get; private set; } = 0.8f;
    public static bool Fullscreen { get; private set; }
    /// <summary>The one-time briefing has been offered (TD-089): it is never offered again.</summary>
    public static bool TutorialOffered { get; private set; }

    public static void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(Path) == Error.Ok)
        {
            LookSensitivity = (float)(double)cfg.GetValue(Section, "look_sensitivity", DefaultLookSensitivity);
            InvertY = (bool)cfg.GetValue(Section, "invert_y", false);
            MasterVolume = (float)(double)cfg.GetValue(Section, "master_volume", 0.8);
            Fullscreen = (bool)cfg.GetValue(Section, "fullscreen", false);
            TutorialOffered = (bool)cfg.GetValue(Section, "tutorial_offered", false);
        }
        LookSensitivity = Mathf.Clamp(LookSensitivity, MinLookSensitivity, MaxLookSensitivity);
        MasterVolume = Mathf.Clamp(MasterVolume, 0f, 1f);
        Apply();
    }

    public static void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue(Section, "look_sensitivity", LookSensitivity);
        cfg.SetValue(Section, "invert_y", InvertY);
        cfg.SetValue(Section, "master_volume", MasterVolume);
        cfg.SetValue(Section, "fullscreen", Fullscreen);
        cfg.SetValue(Section, "tutorial_offered", TutorialOffered);
        cfg.Save(Path);
    }

    public static void SetLookSensitivity(float value)
    {
        LookSensitivity = Mathf.Clamp(value, MinLookSensitivity, MaxLookSensitivity);
    }

    public static void SetInvertY(bool value) => InvertY = value;
    public static void SetTutorialOffered() { TutorialOffered = true; Save(); }

    public static void SetMasterVolume(float value)
    {
        MasterVolume = Mathf.Clamp(value, 0f, 1f);
        ApplyAudio();
    }

    public static void SetFullscreen(bool value)
    {
        Fullscreen = value;
        ApplyDisplay();
    }

    public static void Apply()
    {
        ApplyAudio();
        ApplyDisplay();
    }

    static void ApplyAudio()
    {
        int bus = AudioServer.GetBusIndex("Master");
        AudioServer.SetBusMute(bus, MasterVolume <= 0.001f);
        float db = MasterVolume <= 0.001f ? -80f : Mathf.LinearToDb(MasterVolume);
        AudioServer.SetBusVolumeDb(bus, db);
    }

    static void ApplyDisplay()
    {
        var mode = DisplayServer.WindowGetMode();
        bool isFullscreen = mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen;
        if (Fullscreen && !isFullscreen)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        else if (!Fullscreen && isFullscreen)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
    }
}
