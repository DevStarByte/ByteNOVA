using System;
using System.Collections.Generic;
using Godot;
using Steamworks;

namespace ByteNOVA.Networking.Steam;

/// <summary>
/// Steam's ways in to a friend's game while ByteNOVA is running: an accepted lobby invite, "Join game" in the friends
/// list (rich presence <c>+connect_lobby</c>), and a list of friends who are in a lobby right now.
/// </summary>
public static class SteamInvites
{
    static Callback<GameLobbyJoinRequested_t>? _lobbyJoin;
    static Callback<GameRichPresenceJoinRequested_t>? _presenceJoin;

    /// <summary>Raised with a lobby id when the player accepts an invite or picks "Join game".</summary>
    public static event Action<ulong>? JoinRequested;

    public static void Listen()
    {
        if (!SteamService.Initialized || _lobbyJoin != null) return;
        _lobbyJoin = Callback<GameLobbyJoinRequested_t>.Create(r =>
        {
            GD.Print($"[steam] invite accepted: lobby {r.m_steamIDLobby.m_SteamID} from {SteamFriends.GetFriendPersonaName(r.m_steamIDFriend)}");
            JoinRequested?.Invoke(r.m_steamIDLobby.m_SteamID);
        });
        _presenceJoin = Callback<GameRichPresenceJoinRequested_t>.Create(r =>
        {
            if (TryParseConnect(r.m_rgchConnect, out ulong lobby)) JoinRequested?.Invoke(lobby);
        });
    }

    /// <summary>A lobby id from a launch/connect string such as "+connect_lobby 1234".</summary>
    public static bool TryParseConnect(string? text, out ulong lobby)
    {
        lobby = 0;
        if (string.IsNullOrEmpty(text)) return false;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i + 1 < parts.Length; i++)
            if (parts[i] == "+connect_lobby" && ulong.TryParse(parts[i + 1], out lobby)) return true;
        return false;
    }

    /// <summary>Friends currently in a lobby of this app (name, lobby id). Spacewar is shared, so joining checks it's ByteNOVA.</summary>
    public static List<(string Name, ulong Lobby)> FriendsInLobbies()
    {
        var list = new List<(string, ulong)>();
        if (!SteamService.Initialized) return list;
        var app = SteamUtils.GetAppID();
        int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
        for (int i = 0; i < count; i++)
        {
            var friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
            if (!SteamFriends.GetFriendGamePlayed(friend, out var game)) continue;
            if (game.m_gameID.AppID() != app || !game.m_steamIDLobby.IsValid()) continue;
            list.Add((SteamFriends.GetFriendPersonaName(friend), game.m_steamIDLobby.m_SteamID));
        }
        return list;
    }
}
