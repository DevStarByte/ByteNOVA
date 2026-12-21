using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Godot;
using Steamworks;

namespace ByteNOVA.Networking.Steam;

/// <summary>
/// The one place that starts and pumps the Steam API (TD-077). Development runs as Spacewar (AppID 480): the project
/// carries a steam_appid.txt for runs from source, and <c>--steam-appid=480</c> sets it for exported builds (the file is
/// not exported). Native Valve libraries are loaded from next to the game assembly.
/// </summary>
public static class SteamService
{
    public const uint DevAppId = 480;

    public static bool Initialized { get; private set; }
    public static string? Error { get; private set; }
    static bool _resolverSet;
    static readonly List<SteamMultiplayerPeer> _peers = new();
    static Callback<SteamNetConnectionStatusChangedCallback_t>? _statusCallback;

    /// <summary>Starts Steam if it isn't yet. False (with <see cref="Error"/>) if the client isn't running or refuses.</summary>
    public static bool Init()
    {
        if (Initialized) return true;
        try
        {
            SetResolver();
            foreach (var arg in OS.GetCmdlineUserArgs())
                if (arg.StartsWith("--steam-appid=")) System.Environment.SetEnvironmentVariable("SteamAppId", arg["--steam-appid=".Length..]);
            if (!Packsize.Test()) { Error = "Steamworks.NET was built for another platform (callback packing mismatch)"; return false; }
            if (!DllCheck.Test()) { Error = "Steam API library version mismatch"; return false; }
            if (!SteamAPI.Init()) { Error = "Steam is not running, or you're not logged in (SteamAPI_Init failed)"; return false; }
        }
        catch (DllNotFoundException ex) { Error = $"Steam library not found: {ex.Message}"; return false; }
        Initialized = true;
        Error = null;
        SteamNetworkingUtils.InitRelayNetworkAccess();
        _statusCallback = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        GD.Print($"[steam] initialised: app {SteamUtils.GetAppID()}, user {SteamFriends.GetPersonaName()} ({SteamUser.GetSteamID()})");
        return true;
    }

    /// <summary>Dispatches Steam callbacks; call every frame while Steam is in use.</summary>
    public static void RunCallbacks() { if (Initialized) SteamAPI.RunCallbacks(); }

    public static void Shutdown()
    {
        if (!Initialized) return;
        _statusCallback?.Dispose();
        _statusCallback = null;
        SteamAPI.Shutdown();
        Initialized = false;
    }

    internal static void Register(SteamMultiplayerPeer peer) { if (!_peers.Contains(peer)) _peers.Add(peer); }
    internal static void Unregister(SteamMultiplayerPeer peer) => _peers.Remove(peer);

    static void OnStatusChanged(SteamNetConnectionStatusChangedCallback_t info)
    {
        foreach (var peer in _peers.ToArray()) if (peer.OnStatusChanged(info)) return;
    }

    /// <summary>Points the wrapper's native imports at the Valve library shipped next to our assembly.</summary>
    static void SetResolver()
    {
        if (_resolverSet) return;
        _resolverSet = true;
        string dir = Path.GetDirectoryName(typeof(SteamService).Assembly.Location) ?? "";
        NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, (name, assembly, path) =>
        {
            if (!name.Contains("steam_api", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
            string file = OperatingSystem.IsWindows() ? "steam_api64.dll" : OperatingSystem.IsMacOS() ? "libsteam_api.dylib" : "libsteam_api.so";
            foreach (var candidate in new[] { Path.Combine(dir, file), Path.Combine(AppContext.BaseDirectory, file), file })
                if (NativeLibrary.TryLoad(candidate, out var handle)) return handle;
            return IntPtr.Zero;
        });
    }
}
