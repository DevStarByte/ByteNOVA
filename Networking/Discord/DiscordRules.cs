using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ByteNOVA.Networking.Discord;

public enum PresenceActivity { Menu, Docked, Flying, Eva, Aboard }

/// <summary>What Discord is told about the game. Crew 0 means single player.</summary>
public readonly record struct PresenceState(PresenceActivity Activity, string? Place, int Crew = 0, int MaxCrew = 0);

/// <summary>
/// Engine-free Discord rules (TD-090): presence text from game state, and the join secret that carries a Steam lobby
/// id. The secret arrives from Discord, so decoding is a trust boundary and rejects anything that isn't ours.
/// </summary>
public static class DiscordRules
{
    const string SecretPrefix = "bytenova:1:";

    public static string EncodeJoinSecret(ulong lobby) => SecretPrefix + lobby.ToString(CultureInfo.InvariantCulture);

    public static bool TryDecodeJoinSecret(string? secret, out ulong lobby)
    {
        lobby = 0;
        if (secret == null || !secret.StartsWith(SecretPrefix, StringComparison.Ordinal)) return false;
        var digits = secret.AsSpan(SecretPrefix.Length);
        if (digits.Length is 0 or > 20) return false;
        foreach (char c in digits) if (c is < '0' or > '9') return false;
        return ulong.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out lobby) && IsSteamLobbyId(lobby);
    }

    /// <summary>Steam lobby ids are chat-type (8) Steam ids in the public universe (1).</summary>
    public static bool IsSteamLobbyId(ulong id) => id >> 56 == 1 && (id >> 52 & 0xF) == 8;

    /// <summary>Party id shown to Discord: derived from the lobby, so it doesn't give the joinable id away.</summary>
    public static string PartyId(ulong lobby) =>
        "bn-" + Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(lobby.ToString(CultureInfo.InvariantCulture))))[..16].ToLowerInvariant();

    /// <summary>"Ask to join" is accepted on its own only while the crew has room.</summary>
    public static bool AcceptJoinRequest(int crew, int maxCrew) => crew > 0 && crew < maxCrew;

    /// <summary>Small image asset key and its tooltip: co-op wins while in a session; none in the menu.</summary>
    public static (string Key, string Text)? SmallImage(PresenceState s) =>
        s.Crew > 0 ? ("coop", "In co-op") : s.Activity switch
        {
            PresenceActivity.Docked => ("docked", "Docked"),
            PresenceActivity.Flying => ("flying", "Flying"),
            PresenceActivity.Eva => ("eva", "On EVA"),
            _ => null,
        };

    public static (string Details, string State) Text(PresenceState s)
    {
        string near = string.IsNullOrWhiteSpace(s.Place) ? "" : $" near {s.Place}";
        string details = s.Activity switch
        {
            PresenceActivity.Menu => "In the main menu",
            PresenceActivity.Docked => string.IsNullOrWhiteSpace(s.Place) ? "Docked" : $"Docked at {s.Place}",
            PresenceActivity.Flying => "Flying" + near,
            PresenceActivity.Eva => "On EVA" + near,
            _ => "Aboard ship" + near,
        };
        string state = s.Crew > 0 ? $"In co-op: crew {s.Crew}/{s.MaxCrew}" : s.Activity == PresenceActivity.Menu ? "" : "Solo";
        return (details, state);
    }
}
