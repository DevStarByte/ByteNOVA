using System;
using System.Collections.Generic;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Voice line events the player's own ship can speak.
/// </summary>
public enum VoiceLine
{
    Welcome,
    Docked,
    Undocked,
    ShieldsDown,
    Brownout,
    HullCritical,
    LockAcquired,
    MissileIncoming,
}

/// <summary>
/// Pure rules for ship voice lines: priority, repeat cooldown, welcome and hull-critical triggers.
/// No Godot types.
/// </summary>
public sealed class ShipVoiceLogic
{
    public const double RepeatCooldownS = 20.0;
    public const double WelcomeAwayS = 60.0;
    public const float HullCriticalFraction = 0.30f;

    readonly Dictionary<VoiceLine, double> _lastPlayedS = new();
    string _welcomeShipId = "";
    bool _welcomePlayedForShip;
    double _leftPilotSeatS = double.NegativeInfinity;
    bool _wasInPilotSeat;
    bool _hullCriticalLatched;

    /// <summary>Lower value = more urgent.</summary>
    public static int Priority(VoiceLine line) => line switch
    {
        VoiceLine.MissileIncoming => 0,
        VoiceLine.HullCritical => 1,
        VoiceLine.ShieldsDown => 2,
        VoiceLine.Brownout => 3,
        _ => 4,
    };

    /// <summary>WAV file name (without extension) for a brand event line.</summary>
    public static string EventFile(VoiceLine line) => line switch
    {
        VoiceLine.Docked => "docked",
        VoiceLine.Undocked => "undocked",
        VoiceLine.ShieldsDown => "shields_down",
        VoiceLine.Brownout => "brownout",
        VoiceLine.HullCritical => "hull_critical",
        VoiceLine.LockAcquired => "lock_acquired",
        VoiceLine.MissileIncoming => "missile_incoming",
        _ => "",
    };

    /// <summary>Brand key: first word of the manufacturer name, lower case.</summary>
    public static string? BrandFromManufacturer(string? manufacturer)
    {
        if (string.IsNullOrWhiteSpace(manufacturer)) return null;
        string m = manufacturer.Trim();
        int space = m.IndexOf(' ');
        string first = (space >= 0 ? m[..space] : m).ToLowerInvariant();
        return first.Length == 0 ? null : first;
    }

    /// <summary>
    /// Updates pilot-seat state. Returns true when the welcome line should play now.
    /// Call once per frame with the current seat state.
    /// </summary>
    public bool UpdatePilotSeat(bool inPilotSeat, string? shipId, double nowS)
    {
        bool entered = inPilotSeat && !_wasInPilotSeat;
        if (!inPilotSeat && _wasInPilotSeat) _leftPilotSeatS = nowS;
        _wasInPilotSeat = inPilotSeat;

        if (!entered || string.IsNullOrEmpty(shipId)) return false;
        if (shipId != _welcomeShipId)
        {
            _welcomeShipId = shipId;
            _welcomePlayedForShip = false;
            _hullCriticalLatched = false;
        }
        if (_welcomePlayedForShip && (nowS - _leftPilotSeatS) <= WelcomeAwayS) return false;
        return true;
    }

    /// <summary>
    /// Updates hull fraction. Returns true once when hull drops below 30%, and again only after a repair to >= 30%.
    /// </summary>
    public bool UpdateHullFraction(float fraction)
    {
        if (fraction >= HullCriticalFraction)
        {
            _hullCriticalLatched = false;
            return false;
        }
        if (_hullCriticalLatched) return false;
        _hullCriticalLatched = true;
        return true;
    }

    /// <summary>Returns true when <paramref name="line"/> may start now.</summary>
    public bool CanPlay(VoiceLine line, double nowS, bool currentPlaying, VoiceLine? currentLine)
    {
        if (_lastPlayedS.TryGetValue(line, out double last) && (nowS - last) < RepeatCooldownS) return false;
        if (!currentPlaying || currentLine == null) return true;
        return Priority(line) < Priority(currentLine.Value);
    }

    /// <summary>Records that a line started playing.</summary>
    public void MarkPlayed(VoiceLine line, double nowS)
    {
        _lastPlayedS[line] = nowS;
        if (line == VoiceLine.Welcome) _welcomePlayedForShip = true;
    }

    /// <summary>Clears per-ship state when the active ship changes.</summary>
    public void ResetForShipChange()
    {
        _welcomeShipId = "";
        _welcomePlayedForShip = false;
        _hullCriticalLatched = false;
        _wasInPilotSeat = false;
        _leftPilotSeatS = double.NegativeInfinity;
    }
}
