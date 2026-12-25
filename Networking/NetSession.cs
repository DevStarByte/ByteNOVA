using System;
using ByteNOVA.Networking.Abstractions;
using ByteNOVA.Presentation.Menus;
using Godot;

namespace ByteNOVA.Networking;

public enum NetRole { Offline, Host, Client }

/// <summary>
/// A multiplayer session (TD-077): lives under the scene tree's root so it outlasts scene changes, installs the
/// transport's peer into Godot's MultiplayerAPI, starts the game scene for the host (once listening) and the client
/// (once connected), and ends cleanly: the host leaving or the connection failing takes a client back to the main menu
/// with a message. No session means single player: nothing here runs and no peer exists.
/// </summary>
public partial class NetSession : Node
{
    public const string GameScene = "res://Scenes/Main.tscn";
    public const string MenuScene = "res://Scenes/MainMenu.tscn";

    public static NetSession? Current { get; private set; }
    /// <summary>Shown by the main menu after a session ends (why we're back).</summary>
    public static string? PendingMessage { get; set; }

    public NetRole Role { get; private set; }
    public INetTransport Transport { get; private set; } = null!;
    string? _target;
    bool _ended;

    public static bool IsHost => Current?.Role == NetRole.Host;
    public static bool IsClient => Current?.Role == NetRole.Client;

    /// <summary>Starts hosting (target null) or joining. Any session already running is ended first.</summary>
    public static NetSession Start(SceneTree tree, NetRole role, INetTransport transport, string? target = null)
    {
        Current?.End(null, toMenu: false);
        var session = new NetSession { Name = "NetSession", Role = role, Transport = transport, _target = target };
        Current = session;
        tree.Root.CallDeferred(Node.MethodName.AddChild, session);
        LoadingScreen.Open(tree, role == NetRole.Host ? "Opening the session" : "Connecting to the host");
        return session;
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always; // a paused menu must not stall the connection
        Transport.PeerReady += OnPeerReady;
        Transport.Failed += reason => End(reason);
        Multiplayer.ServerDisconnected += () => End("The host ended the game (or the connection was lost).");
        Multiplayer.ConnectionFailed += () => End("Could not connect to the host.");
        GD.Print($"[net] {Role} over {Transport.Name}{(_target != null ? $" → {_target}" : "")}");
        if (Role == NetRole.Host) Transport.Host();
        else Transport.Join(_target ?? "");
    }

    void OnPeerReady(MultiplayerPeer peer)
    {
        Multiplayer.MultiplayerPeer = peer;
        if (Multiplayer is SceneMultiplayer scene) scene.ServerRelay = false; // crew talk to the host only
        if (Role == NetRole.Host) { GD.Print($"[net] hosting: {Transport.Status}"); LoadingScreen.Enter(); }
        else Multiplayer.ConnectedToServer += () => { GD.Print($"[net] connected as peer {Multiplayer.GetUniqueId()}"); LoadingScreen.Enter(); };
    }

    public override void _Process(double delta) => Steam.SteamService.RunCallbacks();

    /// <summary>Ends the session: closes the connection, forgets the peer and (by default) returns to the main menu.</summary>
    public void End(string? message, bool toMenu = true)
    {
        if (_ended) return;
        _ended = true;
        GD.Print($"[net] session ended{(message != null ? $": {message}" : "")}");
        if (Multiplayer.MultiplayerPeer is { } peer and not OfflineMultiplayerPeer) peer.Close();
        Multiplayer.MultiplayerPeer = null;
        Transport.Shutdown();
        if (Current == this) Current = null;
        LoadingScreen.Close();
        PendingMessage = message;
        QueueFree();
        if (!toMenu || !IsInsideTree()) return;
        GetTree().Paused = false;
        GetTree().ChangeSceneToFile(MenuScene);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) End(null, toMenu: false); // quitting: say goodbye so clients aren't left waiting
    }
}
