using System.Collections.Generic;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Audio;

/// <summary>
/// Speaks short cockpit voice lines for the player's own ship. Brand gives the voice and character;
/// Ruddock ships have no voice (only the existing beeps). Local sound only.
/// </summary>
public partial class ShipVoice : Node
{
    [Export] public CombatWorld Combat { get; set; } = null!;

    ShipController _ship = null!;

    [Export]
    public ShipController Ship
    {
        get => _ship;
        set
        {
            if (_ship == value) return;
            _ship = value;
            OnShipChanged();
        }
    }

    readonly ShipVoiceLogic _logic = new();
    readonly Dictionary<string, AudioStream?> _cache = new();
    AudioStreamPlayer _player = null!;
    PlayerCharacter? _localPlayer;
    bool _docked;
    bool _dockedKnown;
    string? _brand;
    string? _shipId;
    VoiceLine? _currentLine;
    double _nowS;

    public override void _Ready()
    {
        _player = new AudioStreamPlayer { Name = "Voice" };
        AddChild(_player);
        _player.Finished += OnFinished;
        Combat.ShipEventRaised += OnShipEvent;
        FindLocalPlayer();
        SyncShipIdentity();
        SyncDockedState();
    }

    public override void _ExitTree()
    {
        Combat.ShipEventRaised -= OnShipEvent;
        if (_player != null) _player.Finished -= OnFinished;
    }

    public override void _Process(double delta)
    {
        _nowS += delta;
        if (_ship == null || _ship.State == null) return;
        if (_localPlayer == null || !IsInstanceValid(_localPlayer))
        {
            // Player may be created after us; try once when missing.
            if (_localPlayer != null) return;
            FindLocalPlayer();
            if (_localPlayer == null) return;
        }

        bool aboard = IsAboardOwnShip();
        bool inPilotSeat = aboard && _localPlayer.State == PlayerCharacter.Mode.Seated
            && _localPlayer.Seat is PilotSeat ps && ps.Role == StationRole.Pilot && ps.Ship == _ship;

        if (_logic.UpdatePilotSeat(inPilotSeat, _shipId, _nowS))
            TryPlay(VoiceLine.Welcome);

        if (!aboard)
        {
            SyncDockedState();
            return;
        }

        // Hull critical: once below 30%, again only after a repair.
        float hullFraction = _ship.State.Definition.Hull.Integrity > 0f ? _ship.State.HullHealth : 0f;
        if (_logic.UpdateHullFraction(hullFraction))
            TryPlay(VoiceLine.HullCritical);

        // Docked / undocked.
        bool docked = _ship.DockedAt != null;
        if (!_dockedKnown)
        {
            _docked = docked;
            _dockedKnown = true;
        }
        else if (docked != _docked)
        {
            _docked = docked;
            TryPlay(docked ? VoiceLine.Docked : VoiceLine.Undocked);
        }

        // Missile incoming.
        var (incoming, _) = Combat.IncomingMissiles(_ship);
        if (incoming > 0)
            TryPlay(VoiceLine.MissileIncoming);
    }

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (ship != _ship) return;
        if (!IsAboardOwnShip()) return;
        switch (e.Kind)
        {
            case ShipEventKind.ShieldsDown:
                TryPlay(VoiceLine.ShieldsDown);
                break;
            case ShipEventKind.BrownoutStarted:
                TryPlay(VoiceLine.Brownout);
                break;
            case ShipEventKind.LockAcquired:
                TryPlay(VoiceLine.LockAcquired);
                break;
        }
    }

    void TryPlay(VoiceLine line)
    {
        if (_brand == null || _shipId == null) return;
        if (_brand == "ruddock") return;

        bool playing = _player.Playing;
        if (!_logic.CanPlay(line, _nowS, playing, _currentLine)) return;

        string? path = LinePath(line);
        if (path == null) return;
        AudioStream? stream = LoadStream(path);
        if (stream == null) return;

        if (playing) _player.Stop();
        _player.Stream = stream;
        _player.Play();
        _currentLine = line;
        _logic.MarkPlayed(line, _nowS);
    }

    string? LinePath(VoiceLine line)
    {
        if (line == VoiceLine.Welcome)
            return $"res://Assets/Audio/Voice/welcome/{_shipId}.wav";
        string file = ShipVoiceLogic.EventFile(line);
        if (file.Length == 0 || _brand == null) return null;
        return $"res://Assets/Audio/Voice/{_brand}/{file}.wav";
    }

    AudioStream? LoadStream(string path)
    {
        if (_cache.TryGetValue(path, out var cached)) return cached;
        AudioStream? stream = null;
        if (ResourceLoader.Exists(path))
            stream = GD.Load<AudioStream>(path);
        _cache[path] = stream;
        return stream;
    }

    void OnFinished()
    {
        _currentLine = null;
    }

    void OnShipChanged()
    {
        _logic.ResetForShipChange();
        _currentLine = null;
        _dockedKnown = false;
        _docked = false;
        if (_player != null && _player.Playing) _player.Stop();
        SyncShipIdentity();
        SyncDockedState();
    }

    void SyncShipIdentity()
    {
        _brand = null;
        _shipId = null;
        if (_ship?.State == null) return;
        _shipId = _ship.State.Definition.Id;
        _brand = ShipVoiceLogic.BrandFromManufacturer(_ship.State.Definition.Manufacturer);
    }

    void SyncDockedState()
    {
        if (_ship == null) return;
        _docked = _ship.DockedAt != null;
        _dockedKnown = true;
    }

    void FindLocalPlayer()
    {
        foreach (var node in GetTree().GetNodesInGroup(PlayerCharacter.Group))
        {
            if (node is PlayerCharacter p && p.Controls.IsLocal)
            {
                _localPlayer = p;
                return;
            }
        }
    }

    bool IsAboardOwnShip()
    {
        var p = _localPlayer;
        if (p == null || !IsInstanceValid(p)) return false;
        if (_ship == null) return false;
        if (p.State == PlayerCharacter.Mode.Eva) return false;
        if (p.State == PlayerCharacter.Mode.Seated)
            return p.Seat != null && p.Seat.Ship == _ship;
        // On foot: aboard if standing in this ship's interior.
        return p.Interior != null && p.Interior.Ship == _ship;
    }
}
