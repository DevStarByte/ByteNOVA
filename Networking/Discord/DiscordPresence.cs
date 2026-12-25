using System;
using System.Linq;
using System.Threading.Tasks;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Networking.Steam;
using DiscordRPC;
using DiscordRPC.Message;
using Godot;
using Steamworks;

namespace ByteNOVA.Networking.Discord;

/// <summary>
/// Discord Rich Presence over the local Discord client (TD-090), an autoload. Shows what the player is doing, and while
/// in a Steam co-op lobby a party; the host also offers a join secret carrying the lobby id, so friends can join (or ask
/// to) from Discord. Discord missing or closed is silent: the library keeps retrying in the background. Off in headless
/// runs (tests, smoke test) and with <c>--no-discord</c>.
/// </summary>
public partial class DiscordPresence : Node
{
    const double UpdateEveryS = 5;
    DiscordRpcClient? _client; // set by the background setup once ready; only the main thread uses it after that
    readonly DateTime _started = DateTime.UtcNow;
    double _untilUpdate;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless" || OS.GetCmdlineUserArgs().Contains("--no-discord")) { QueueFree(); return; }
        ProcessMode = ProcessModeEnum.Always;
        string launch = LaunchCommand();
        Task.Run(() => Setup(launch)); // registering runs xdg-mime: keep it off the startup path
    }

    void Setup(string launch)
    {
        try
        {
            var client = new DiscordRpcClient(Core.Config.GameSettings.DiscordAppId, autoEvents: false);
            client.OnReady += (_, m) => GD.Print($"[discord] connected: {m.User?.Username}");
            client.OnPresenceUpdate += (_, m) => GD.Print($"[discord] presence: {m.Presence?.Details} | {m.Presence?.State}");
            client.OnJoin += (_, m) => Callable.From(() => OnJoin(m)).CallDeferred();
            client.OnJoinRequested += (_, m) => Callable.From(() => OnJoinRequested(m)).CallDeferred();
            try
            {
                if (client.RegisterUriScheme(null, launch)) client.SetSubscription(EventType.Join | EventType.JoinRequest);
            }
            catch (Exception ex) { GD.Print($"[discord] joining from Discord unavailable: {ex.Message}"); }
            client.Initialize();
            _client = client;
        }
        catch (Exception ex) { GD.Print($"[discord] presence off: {ex.Message}"); }
    }

    /// <summary>What Discord runs to start the game for a joiner: the export, or the editor binary with this project.</summary>
    static string LaunchCommand()
    {
        // A launcher script (e.g. one that sets the Steam app id) can name itself as the command to register.
        if (System.Environment.GetEnvironmentVariable("BYTENOVA_LAUNCH") is { Length: > 0 } custom) return $"\"{custom}\"";
        string exe = OS.GetExecutablePath();
        if (OS.HasFeature("template")) return $"\"{exe}\"";
        return RegisteredLauncher() ?? $"\"{exe}\" --path \"{ProjectSettings.GlobalizePath("res://").TrimEnd('/')}\"";
    }

    /// <summary>A launcher script or export already registered on Linux: a run from source must not replace it.</summary>
    static string? RegisteredLauncher()
    {
        try
        {
            string file = $"{System.Environment.GetEnvironmentVariable("HOME")}/.local/share/applications/discord-{Core.Config.GameSettings.DiscordAppId}.desktop";
            if (!System.IO.File.Exists(file)) return null;
            string? exec = System.IO.File.ReadLines(file).FirstOrDefault(l => l.StartsWith("Exec=", StringComparison.Ordinal));
            if (exec == null || !exec.EndsWith(" %u", StringComparison.Ordinal) || exec.Contains("\" --path \"")) return null;
            return exec["Exec=".Length..^" %u".Length];
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }

    public override void _Process(double delta)
    {
        if (_client is not { } client) return;
        // DiscordRichPresence throws from Invoke while no Discord client is connected; nothing to pump then.
        try { client.Invoke(); } catch (NullReferenceException) { return; }
        if ((_untilUpdate -= delta) > 0) return;
        _untilUpdate = UpdateEveryS;
        var state = CurrentState(out ulong lobby, out bool host);
        var (details, text) = DiscordRules.Text(state);
        var presence = new RichPresence
        {
            Details = details,
            State = text,
            Timestamps = new Timestamps(_started),
            Assets = new Assets { LargeImageKey = "logo", LargeImageText = "ByteNOVA" },
        };
        if (DiscordRules.SmallImage(state) is { } small) { presence.Assets.SmallImageKey = small.Key; presence.Assets.SmallImageText = small.Text; }
        if (lobby != 0)
        {
            presence.Party = new Party { ID = DiscordRules.PartyId(lobby), Size = state.Crew, Max = state.MaxCrew, Privacy = Party.PrivacySetting.Private };
            if (host) presence.Secrets = new Secrets { JoinSecret = DiscordRules.EncodeJoinSecret(lobby) };
        }
        client.SetPresence(presence);
    }

    PresenceState CurrentState(out ulong lobby, out bool host)
    {
        lobby = 0;
        host = NetSession.IsHost;
        int crew = 0, max = 0;
        if (NetSession.Current is { } session)
        {
            if (session.Transport is SteamTransport { } steam && steam.Lobby != CSteamID.Nil && SteamService.Initialized)
            {
                lobby = steam.Lobby.m_SteamID;
                crew = SteamMatchmaking.GetNumLobbyMembers(steam.Lobby);
                max = SteamTransport.MaxMembers;
            }
            else { crew = session.Multiplayer.GetPeers().Length + 1; max = SteamTransport.MaxMembers; }
        }
        if (GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player") is not { } player) return new(PresenceActivity.Menu, null, crew, max);
        var ship = player.OwnShip;
        if (NetSession.IsClient) return new(PresenceActivity.Aboard, NearestPlace(ship), crew, max);
        if (player.FlightInput.NearestPort() is { } port && port.Docked == ship)
            return new(PresenceActivity.Docked, port.Station?.DisplayName ?? NearestPlace(ship), crew, max);
        return new(player.Eva.Active ? PresenceActivity.Eva : PresenceActivity.Flying, NearestPlace(player.Eva.Active ? player : ship), crew, max);
    }

    /// <summary>The nav computer's nearest destination (belt field, bodies, stations).</summary>
    string? NearestPlace(Node3D at)
    {
        if (GetTree().CurrentScene?.GetNodeOrNull<Gameplay.Ships.NavigationComputer>("NavigationComputer") is not { } nav || nav.Destinations.Count == 0) return null;
        var here = World.Universe.WorldOrigin.ToUniverse(at.GlobalPosition);
        return nav.Destinations.MinBy(d => here.DistanceTo(d.Station?.UniversePos ?? (d.BodyId != null ? nav.System.System.PositionOf(d.BodyId, nav.System.TimeS) : d.Fixed))).Name;
    }

    void OnJoin(JoinMessage message)
    {
        if (!DiscordRules.TryDecodeJoinSecret(message.Secret, out ulong lobby)) { GD.Print("[discord] join ignored: not a ByteNOVA secret"); return; }
        if (NetSession.Current?.Transport is SteamTransport { } steam && steam.Lobby.m_SteamID == lobby) { GD.Print("[discord] join ignored: already in that lobby"); return; }
        GD.Print($"[discord] joining Steam lobby {lobby}");
        NetSession.Start(GetTree(), NetRole.Client, new SteamTransport(), lobby.ToString()); // same path as --steam-join; the transport validates the lobby
    }

    void OnJoinRequested(JoinRequestMessage message)
    {
        var state = CurrentState(out ulong lobby, out bool host);
        bool accept = host && lobby != 0 && DiscordRules.AcceptJoinRequest(state.Crew, state.MaxCrew);
        GD.Print($"[discord] {message.User?.Username} asks to join: {(accept ? "accepted" : "declined")}");
        _client?.Respond(message, accept);
    }

    public override void _ExitTree()
    {
        _client?.Dispose(); // clears the presence
        _client = null;
    }
}
