using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Audio;

/// <summary>
/// Cockpit audio cues from ship events. Hard sci-fi: no sound travels through vacuum, so everything is heard inside the
/// player's ship: own guns and impacts through the hull, other ships' hits and destruction as quieter sensor cues.
/// M toggles mute (master bus).
/// A manufacturer's own gun has its own sound: Assets/Audio/Guns/&lt;weapon id&gt;.wav; without one it uses the standard report.
/// </summary>
public partial class CockpitAudio : Node
{
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public float LockTickInterval { get; set; } = 0.22f;
    /// <summary>Attenuation for events on other ships (sensor-synthesised cues), dB.</summary>
    [Export] public float ExternalDb { get; set; } = -9f;

    enum Cue { Gun, ShieldHit, HullHit, LockTick, LockComplete, Warning, Explosion, MissileLaunch, MissileWarning }

    readonly Dictionary<Cue, AudioStreamPlayer> _players = new();
    readonly RandomNumberGenerator _rng = new();
    AudioStreamPlayer _hum = null!;
    AudioStreamPlayer _hiss = null!;
    double _sinceTick, _sinceMissileChirp;
    readonly Dictionary<string, AudioStreamPlayer?> _guns = new();

    public override void _Ready()
    {
        Add(Cue.Gun, ProceduralSounds.Autocannon(), polyphony: 8);
        Add(Cue.ShieldHit, ProceduralSounds.ShieldHit(), polyphony: 4);
        Add(Cue.HullHit, ProceduralSounds.HullHit(), polyphony: 4);
        Add(Cue.LockTick, ProceduralSounds.LockTick(), polyphony: 1);
        Add(Cue.LockComplete, ProceduralSounds.LockComplete(), polyphony: 1);
        Add(Cue.Warning, ProceduralSounds.WarningBeep(), polyphony: 1);
        Add(Cue.Explosion, ProceduralSounds.Explosion(), polyphony: 3);
        Add(Cue.MissileLaunch, ProceduralSounds.MissileLaunch(), polyphony: 2);
        Add(Cue.MissileWarning, ProceduralSounds.MissileWarning(), polyphony: 1);
        Combat.MissileDetonated += OnMissileDetonated;
        _hum = new AudioStreamPlayer { Stream = ProceduralSounds.BrownoutHum(), VolumeDb = -18f };
        AddChild(_hum);
        _hiss = new AudioStreamPlayer { Stream = ProceduralSounds.Hiss(), VolumeDb = -80f };
        AddChild(_hiss);
        Combat.ShipEventRaised += OnShipEvent;
    }

    public override void _ExitTree()
    {
        Combat.ShipEventRaised -= OnShipEvent;
        Combat.MissileDetonated -= OnMissileDetonated;
    }

    void OnMissileDetonated(Vector3 at, bool hit)
    {
        float distance = at.DistanceTo(Ship.GlobalPosition);
        if (distance < 3000f) Play(Cue.Explosion, ExternalDb - distance / 300f, pitch: hit ? 1.3f : 1.6f);
    }

    double _sinceKlaxon = 2.0;

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("toggle_mute")) AudioServer.SetBusMute(0, !AudioServer.IsBusMute(0));
    }

    public override void _Process(double delta)
    {
        // Venting hiss, louder the faster air escapes (fades with the pressure, as real venting does).
        float leak = Ship.State.Atmosphere?.LeakRateKgPerS ?? 0f;
        if (leak > 0.001f)
        {
            if (!_hiss.Playing) _hiss.Play();
            _hiss.VolumeDb = Mathf.Clamp(-30f + 10f * Mathf.Log(leak * 100f) / Mathf.Log(10f), -40f, -4f);
        }
        else if (_hiss.Playing) _hiss.Stop();

        // Abandon-ship klaxon (TD-083): a low two-second whoop while the ship is doomed.
        _sinceKlaxon += delta;
        if (Simulation.Crew.Evacuation.Doomed(Ship.State) != null && _sinceKlaxon >= 2.0)
        {
            _sinceKlaxon = 0;
            Play(Cue.Warning, 2f, pitch: 0.5f);
        }

        // Missile warning chirps faster as the nearest missile homing on us closes in.
        var (incoming, nearest) = Combat.IncomingMissiles(Ship);
        _sinceMissileChirp += delta;
        if (incoming > 0 && _sinceMissileChirp >= Mathf.Clamp(nearest / 4000f, 0.08f, 0.6f))
        {
            _sinceMissileChirp = 0;
            Play(Cue.MissileWarning);
        }

        // Lock tone repeats while the lock computer is working.
        if (Ship.State.Sensors.LockStatus != LockStatus.Locking) { _sinceTick = LockTickInterval; return; }
        _sinceTick += delta;
        if (_sinceTick < LockTickInterval) return;
        _sinceTick = 0;
        Play(Cue.LockTick);
    }

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        bool own = ship == Ship;
        bool byPlayer = e.SourceId >= 0 && e.SourceId == Combat.IdOf(Ship);
        switch (e.Kind)
        {
            case ShipEventKind.WeaponFired when own:
                PlayGun(e.Slot);
                break;
            case ShipEventKind.ShieldHit when own || byPlayer:
                Play(Cue.ShieldHit, own ? 0f : ExternalDb, _rng.RandfRange(0.95f, 1.05f));
                break;
            case ShipEventKind.HullHit when own || byPlayer:
                Play(Cue.HullHit, own ? 0f : ExternalDb, _rng.RandfRange(0.9f, 1.1f));
                break;
            case ShipEventKind.ShieldsDown when own:
                Play(Cue.Warning, pitch: 0.75f);
                break;
            case ShipEventKind.Destroyed:
                Play(Cue.Explosion, own ? 0f : ExternalDb + 4f);
                break;
            case ShipEventKind.MissileLaunched when own:
                Play(Cue.MissileLaunch);
                break;
            case ShipEventKind.CountermeasureDeployed when own:
                Play(Cue.Gun, -4f, pitch: 0.55f);
                break;
            case ShipEventKind.LockAcquired when own:
                Play(Cue.LockComplete);
                break;
            case ShipEventKind.BrownoutStarted when own:
                Play(Cue.Warning);
                _hum.Play();
                break;
            case ShipEventKind.BrownoutEnded when own:
                _hum.Stop();
                break;
        }
    }

    void PlayGun(string? slot)
    {
        float pitch = _rng.RandfRange(0.94f, 1.06f);
        string id = Ship.State.Components.FirstOrDefault(c => c.Slot == slot)?.Definition.Id ?? "";
        if (!_guns.TryGetValue(id, out var own))
        {
            string path = $"res://Assets/Audio/Guns/{id}.wav";
            if (ResourceLoader.Exists(path)) AddChild(own = new AudioStreamPlayer { Stream = GD.Load<AudioStream>(path), MaxPolyphony = 8, VolumeDb = BaseDb(Cue.Gun) });
            _guns[id] = own;
        }
        if (own == null) { Play(Cue.Gun, pitch: pitch); return; }
        own.PitchScale = pitch;
        own.Play();
    }

    void Add(Cue cue, AudioStream stream, int polyphony)
    {
        var player = new AudioStreamPlayer { Stream = stream, MaxPolyphony = polyphony, VolumeDb = BaseDb(cue) };
        AddChild(player);
        _players[cue] = player;
    }

    void Play(Cue cue, float extraDb = 0f, float pitch = 1f)
    {
        var player = _players[cue];
        player.PitchScale = pitch;
        player.VolumeDb = BaseDb(cue) + extraDb;
        player.Play();
    }

    static float BaseDb(Cue cue) => cue switch
    {
        Cue.Gun => -10f, Cue.ShieldHit => -6f, Cue.HullHit => -4f, Cue.LockTick => -14f,
        Cue.LockComplete => -10f, Cue.Warning => -10f, Cue.Explosion => -2f, Cue.MissileLaunch => -6f,
        Cue.MissileWarning => -12f, _ => 0f,
    };
}
