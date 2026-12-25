using System;
using ByteNOVA.Networking.Abstractions;
using Godot;
using Steamworks;

namespace ByteNOVA.Networking.Steam;

/// <summary>
/// Steam path (TD-077): the host creates a friends-only lobby and listens for P2P connections; a friend joins the lobby
/// (Steam invite, "Join game" in the friends list, the menu's friend list, or <c>--steam-join=&lt;lobby&gt;</c>) and
/// connects P2P to the lobby's owner.
/// </summary>
public sealed class SteamTransport : INetTransport
{
    public const int MaxMembers = 4;
    /// <summary>Lobby data key marking a ByteNOVA lobby (Spacewar's AppID is shared with every other test game).</summary>
    public const string GameKey = "game";
    public const string GameValue = "bytenova";
    /// <summary>Replication protocol: host and crew must run builds that agree on it.</summary>
    public const string ProtocolKey = "proto";
    public static string Protocol => ByteNOVA.Networking.Replication.ShipSnapshot.FormatVersion.ToString();

    CallResult<LobbyCreated_t>? _created;
    CallResult<LobbyEnter_t>? _entered;
    SteamMultiplayerPeer? _peer;

    public CSteamID Lobby { get; private set; } = CSteamID.Nil;
    public string Name => "Steam";
    public string Status { get; private set; } = "";
    public event Action<MultiplayerPeer>? PeerReady;
    public event Action<string>? Failed;

    public void Host()
    {
        if (!SteamService.Init()) { Failed?.Invoke(SteamService.Error ?? "Steam failed to start"); return; }
        Status = "CREATING STEAM LOBBY...";
        _created = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
        _created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, MaxMembers));
    }

    void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
    {
        if (ioFailure || result.m_eResult != EResult.k_EResultOK) { Failed?.Invoke($"Steam could not create a lobby ({result.m_eResult})"); return; }
        Lobby = new CSteamID(result.m_ulSteamIDLobby);
        SteamMatchmaking.SetLobbyData(Lobby, GameKey, GameValue);
        SteamMatchmaking.SetLobbyData(Lobby, ProtocolKey, Protocol);
        SteamMatchmaking.SetLobbyData(Lobby, "host", SteamFriends.GetPersonaName());
        SteamFriends.SetRichPresence("connect", $"+connect_lobby {Lobby.m_SteamID}");
        SteamFriends.SetRichPresence("status", "Hosting ByteNOVA");
        GD.Print($"[steam] lobby created: {Lobby.m_SteamID}");
        try { _peer = SteamMultiplayerPeer.CreateHost(); }
        catch (InvalidOperationException ex) { Failed?.Invoke(ex.Message); return; }
        Status = $"STEAM LOBBY {Lobby.m_SteamID}";
        PeerReady?.Invoke(_peer);
    }

    public void Join(string target)
    {
        if (!SteamService.Init()) { Failed?.Invoke(SteamService.Error ?? "Steam failed to start"); return; }
        if (!ulong.TryParse(target, out ulong id)) { Failed?.Invoke($"Not a Steam lobby id: {target}"); return; }
        Status = $"JOINING STEAM LOBBY {id}...";
        _entered = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
        _entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(id)));
    }

    void OnLobbyEntered(LobbyEnter_t result, bool ioFailure)
    {
        if (ioFailure || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
        { Failed?.Invoke($"Could not enter the Steam lobby (response {result.m_EChatRoomEnterResponse})"); return; }
        Lobby = new CSteamID(result.m_ulSteamIDLobby);
        if (SteamMatchmaking.GetLobbyData(Lobby, GameKey) != GameValue) { Leave(); Failed?.Invoke("That lobby isn't a ByteNOVA game"); return; }
        if (SteamMatchmaking.GetLobbyData(Lobby, ProtocolKey) != Protocol) { Leave(); Failed?.Invoke("The host runs a different ByteNOVA build: update both to the same version"); return; }
        var owner = SteamMatchmaking.GetLobbyOwner(Lobby);
        if (owner == SteamUser.GetSteamID()) { Leave(); Failed?.Invoke("That is your own lobby"); return; }
        GD.Print($"[steam] entered lobby {Lobby.m_SteamID}, host {SteamFriends.GetFriendPersonaName(owner)} ({owner})");
        try { _peer = SteamMultiplayerPeer.CreateClient(owner); }
        catch (InvalidOperationException ex) { Leave(); Failed?.Invoke(ex.Message); return; }
        Status = $"STEAM LOBBY {Lobby.m_SteamID} · HOST {SteamFriends.GetFriendPersonaName(owner)}";
        PeerReady?.Invoke(_peer);
    }

    /// <summary>Opens Steam's invite dialog for the lobby (needs the Steam overlay: launch through Steam or with it injected).</summary>
    public bool Invite()
    {
        if (!SteamService.Initialized || Lobby == CSteamID.Nil) return false;
        SteamFriends.ActivateGameOverlayInviteDialog(Lobby);
        return true;
    }

    /// <summary>The Steam id Steam authenticated for this connection (never what the client says about itself).</summary>
    public string? IdentityOf(long peer) =>
        _peer != null && _peer.Connections.TryGetValue((int)peer, out var connection) && SteamNetworkingSockets.GetConnectionInfo(connection, out var info)
        && info.m_identityRemote.GetSteamID() is var id && id.IsValid() ? $"steam:{id.m_SteamID}" : null;

    void Leave()
    {
        if (Lobby != CSteamID.Nil) SteamMatchmaking.LeaveLobby(Lobby);
        Lobby = CSteamID.Nil;
    }

    public void Shutdown()
    {
        _peer?.Close();
        _peer = null;
        Leave();
        if (SteamService.Initialized) SteamFriends.ClearRichPresence();
    }
}
