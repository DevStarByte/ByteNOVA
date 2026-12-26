using System;
using System.Linq;
using ByteNOVA.Core.Config;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Steam;
using ByteNOVA.Networking.Transports;
using ByteNOVA.Gameplay.Player;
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
    Control _join = null!;
    CharacterCreator _creator = null!;
    VBoxContainer _lobbies = null!;
    Label _message = null!;
    static bool _commandLineHandled;
    VBoxContainer _column = null!;
    SettingsPanel _settingsPanel = null!;
    Button _play = null!;
    Button _settingsButton = null!;
    DirectionalLight3D _sun = null!;
    MeshInstance3D? _planet;

    public override void _Ready()
    {
        GameSettings.Load();
        if (NetSession.PendingMessage != null && OS.GetCmdlineUserArgs().Contains("--net-test-client=hostquit"))
        {
            GD.Print($"[net-test] client back at the main menu: {NetSession.PendingMessage}");
            GetTree().Quit(0);
            return;
        }
        if (!_commandLineHandled && StartFromCommandLine()) return;
        if (ShouldBootDirectly())
        {
            Callable.From(() => GetTree().ChangeSceneToFile("res://Scenes/Main.tscn")).CallDeferred(); // not inside _Ready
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
        _join = BuildJoin();
        _column.AddChild(_main);
        _column.AddChild(_settings);
        _column.AddChild(_join);
        _creator = new CharacterCreator { Visible = false };
        _creator.Back += () => ShowMain();
        _creator.Started += () =>
        {
            _play.Text = $"Play as {PlayerProfile.Current.Name}";
            ShowMain();
            Play();
        };
        _column.AddChild(_creator);
        _message.Text = NetSession.PendingMessage ?? "";
        NetSession.PendingMessage = null;
        if (OS.GetCmdlineUserArgs().Contains("--steam-selftest")) AddChild(new Core.Diagnostics.SteamSelfTest());
        ShowMain();
        Sunrise();
        if (OS.GetCmdlineUserArgs().Contains("--creator")) // diagnostics: open the creator and save a picture of it
        {
            ShowCreator();
            GetTree().CreateTimer(2.5).Timeout += () =>
            {
                var path = ProjectSettings.GlobalizePath("user://creator_view.png");
                if (GetViewport().GetTexture().GetImage().SavePng(path) == Error.Ok) GD.Print($"Creator snapshot: {path}");
            };
        }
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
        if (NetSession.Current == null) SteamService.RunCallbacks(); // invites arrive while the menu is open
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
        return args.Contains("--smoke-test") || args.Contains("--shipyard-test") || args.Contains("--multicrew-test")
            || args.Any(a => a.StartsWith("--autoplay", StringComparison.Ordinal))
            || args.Contains("--seated")
            || args.Contains("--eva")
            || args.Contains("--docked")
            || args.Contains("--tutorial")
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

        _message = new Label { ThemeTypeVariation = "Caption", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(540, 0) };
        box.AddChild(_message);
        // A new game starts in the character creator; Play goes straight in (offering the tutorial once, TD-089) as the character made last (TD-088).
        _play = MenuItem(PlayerProfile.Exists ? $"Play as {PlayerProfile.Current.Name}" : "Play", Play);
        box.AddChild(MenuItem("New game", ShowCreator));
        box.AddChild(_play);
        // The tutorial (TD-089) is optional and can be played again at any time from here (TD-112).
        box.AddChild(MenuItem("Play tutorial (Veyra Highport)", () => StartGame(briefing: true)));
        // Offered once, the first time a game starts (TD-089): the tutorial at Veyra Highport, or straight into the belt.
        _briefing = MenuItem("Play the tutorial at Veyra Highport", () => StartGame(briefing: true));
        _noBriefing = MenuItem("Skip the tutorial: start in the Kessin belt", () => StartGame(briefing: false));
        _briefing.Visible = _noBriefing.Visible = false;
        box.AddChild(_briefing);
        box.AddChild(_noBriefing);
        box.AddChild(MenuItem("Host co-op (Steam)", HostSteam));
        box.AddChild(MenuItem("Join co-op (Steam)", ShowJoin));
        _settingsButton = MenuItem("Settings", ShowSettings);
        box.AddChild(_settingsButton);
        box.AddChild(MenuItem("Quit to desktop", () => GetTree().Quit()));

        box.AddChild(Spacer(40));
        box.AddChild(new Label { Text = "In game, Tab raises your wrist device (its manual lists the controls) and Esc pauses.", ThemeTypeVariation = "Caption" });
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

    Button _briefing = null!, _noBriefing = null!;

    void ShowCreator()
    {
        _main.Visible = _settings.Visible = _join.Visible = false;
        _creator.Visible = true;
        _creator.FirstFocus.CallDeferred(Control.MethodName.GrabFocus);
    }

    void Play()
    {
        if (!PlayerProfile.Exists) { ShowCreator(); return; }
        if (GameSettings.TutorialOffered) { StartGame(briefing: false); return; }
        _play.Visible = false;
        _briefing.Visible = _noBriefing.Visible = true;
        _briefing.GrabFocus();
    }

    void StartGame(bool briefing)
    {
        if (!GameSettings.TutorialOffered) GameSettings.SetTutorialOffered();
        Gameplay.Tutorial.Briefing.Requested = briefing;
        LoadingScreen.Open(GetTree());
        LoadingScreen.Enter();
    }

    void ShowMain(Button? focus = null)
    {
        _creator.Visible = false;
        _main.Visible = true;
        _settings.Visible = false;
        _join.Visible = false;
        (focus ?? _play).CallDeferred(Control.MethodName.GrabFocus);
    }

    void ShowSettings()
    {
        _creator.Visible = false;
        _join.Visible = false;
        _main.Visible = false;
        _settings.Visible = true;
        _settingsPanel.FocusFirst();
    }

    // --- Co-op (TD-077)

    void HostSteam()
    {
        _message.Text = "Starting Steam and creating a friends-only lobby...";
        NetSession.Start(GetTree(), NetRole.Host, new SteamTransport());
    }

    void JoinSteam(ulong lobby)
    {
        _message.Text = $"Joining lobby {lobby}...";
        NetSession.Start(GetTree(), NetRole.Client, new SteamTransport(), lobby.ToString());
    }

    Control BuildJoin()
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        box.AddChild(new Label { Text = "Join co-op", ThemeTypeVariation = "Heading" });
        box.AddChild(new Label
        {
            Text = "Accept a friend's Steam invite (or pick Join game on them in your Steam friends list) while this screen is open, or pick a friend below.",
            ThemeTypeVariation = "Caption", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(540, 0),
        });
        _lobbies = new VBoxContainer();
        box.AddChild(_lobbies);
        box.AddChild(MenuItem("Refresh", RefreshLobbies));
        box.AddChild(MenuItem("Back", () => ShowMain()));
        return box;
    }

    void ShowJoin()
    {
        _creator.Visible = false;
        _main.Visible = false;
        _settings.Visible = false;
        _join.Visible = true;
        if (!SteamService.Init()) { _message.Text = SteamService.Error ?? "Steam failed to start."; ShowMain(); return; }
        SteamInvites.Listen();
        SteamInvites.JoinRequested -= JoinSteam;
        SteamInvites.JoinRequested += JoinSteam;
        RefreshLobbies();
    }

    void RefreshLobbies()
    {
        foreach (var child in _lobbies.GetChildren()) child.QueueFree();
        var friends = SteamInvites.FriendsInLobbies();
        if (friends.Count == 0) _lobbies.AddChild(new Label { Text = "No friends in a lobby right now.", ThemeTypeVariation = "Caption" });
        foreach (var (name, lobby) in friends) _lobbies.AddChild(MenuItem($"Join {name}", () => JoinSteam(lobby)));
    }

    /// <summary>
    /// Command-line starts: --steam-host, --steam-join=&lt;lobby&gt; (or Steam's "+connect_lobby &lt;id&gt;"), and for tests and
    /// LAN debugging --host-enet[=port], --join-enet=address[:port], --net-test[=port], --coop-ships-test[=port]. True if a session started.
    /// </summary>
    bool StartFromCommandLine()
    {
        _commandLineHandled = true;
        var args = OS.GetCmdlineUserArgs();
        string? Value(string prefix) => args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
        int Port(string? text) => int.TryParse(text?.TrimStart('='), out int p) ? p : EnetTransport.DefaultPort;
        if (args.Contains("--steam-host")) { NetSession.Start(GetTree(), NetRole.Host, new SteamTransport()); return true; }
        string? lobby = Value("--steam-join=");
        if (lobby == null && SteamInvites.TryParseConnect(string.Join(' ', OS.GetCmdlineArgs()), out ulong fromSteam)) lobby = fromSteam.ToString();
        if (lobby != null) { NetSession.Start(GetTree(), NetRole.Client, new SteamTransport(), lobby); return true; }
        if (args.FirstOrDefault(a => a.StartsWith("--host-enet") || a.StartsWith("--net-test") && !a.StartsWith("--net-test-client") || a.StartsWith("--coop-ships-test")) is { } host)
        {
            NetSession.Start(GetTree(), NetRole.Host, new EnetTransport(Port(host.Contains('=') ? host[(host.IndexOf('=') + 1)..] : null)));
            return true;
        }
        if (Value("--join-enet=") is { } address) { NetSession.Start(GetTree(), NetRole.Client, new EnetTransport(), address); return true; }
        return false;
    }

    static Button MenuItem(string text, Action action)
    {
        var b = new Button { Text = text, ThemeTypeVariation = "MenuItem", Alignment = HorizontalAlignment.Left, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        b.Pressed += action;
        return b;
    }

    static Control Spacer(float h) => new() { CustomMinimumSize = new Vector2(0, h) };
}
