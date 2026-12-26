using System;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Presentation.Diegetic;
using Godot;

namespace ByteNOVA.Gameplay.Tutorial;

/// <summary>
/// The optional one-time briefing (TD-089), offered when a first game starts and played in the world: you wake in Veyra
/// Highport's infirmary, the medic on duty walks over to the briefing spot and talks you through the wrist device and
/// the concourse; dock control takes over on the radio for boarding, undocking and docking. What is said shows as
/// subtitles on the infirmary's briefing screen and on the visor; a beacon light marks where to go next. No arrows, no
/// overlay. Each step waits for you to do it; fly more than 30 km away and the briefing ends.
/// </summary>
public partial class Briefing : Node
{
    public const string Group = "briefing";
    /// <summary>Set by the main menu: start the next game with the briefing.</summary>
    public static bool Requested { get; set; }

    sealed record Step(string Speaker, string Line, Func<bool> Done, Func<Vector3?> Beacon, float MinS = 4f);

    Step[] _steps = Array.Empty<Step>();
    public int StepIndex { get; private set; }
    public bool Finished { get; private set; }
    public string Speaker => Finished ? "" : _steps[StepIndex].Speaker;
    public string Subtitle => Finished ? "" : _steps[StepIndex].Line;
    public int StepCount => _steps.Length;

    PlayerCharacter _player = null!;
    World.Stations.OrbitalAnchor _station = null!;
    World.Stations.StationLife? _life;
    Simulation.Stations.Npc? _briefer;
    Node3D _beacon = null!;
    WorldScreen _screen = null!;
    AudioStreamPlayer _voice = null!;
    float _inStep, _time;
    bool _waved;

    public override void _Ready()
    {
        AddToGroup(Group);
        _voice = new AudioStreamPlayer { Name = "BriefingVoice", VolumeDb = 0f };
        AddChild(_voice);
        var scene = GetTree().CurrentScene;
        _player = scene.GetNode<PlayerCharacter>("Player");
        _station = scene.GetNode<World.Stations.OrbitalAnchor>("VeyraHighport");
        var highport = _station.GetNode<Node3D>("Highport");
        var hull = highport.GetNode<ShipInterior>("Hull");
        var port = highport.GetNode<DockingPort>("DockingPort");
        var exchange = highport.GetNode<TradeTerminal>("Hull/Concourse/ExchangeTerminal");
        var gantry = highport.GetNode<Node3D>("Gantry");
        var wrist = scene.GetNodeOrNull<WristDevice>("Wrist");
        var ship = _player.OwnShip;
        var seat = ship.GetNode<Node3D>("PilotSeat");
        _life = highport.GetNodeOrNull<World.Stations.StationLife>("StationLife");
        string medic = "MEDIC";
        _steps = new Step[]
        {
            new(medic, "Morning, pilot. Medical's done and you're fit to fly. Let me walk you through the essentials.", () => true, () => null, 7f),
            new(medic, "Raise your wrist: that's Tab. Credits, your hold, your contracts, and the suit's manual on the last page.", () => wrist?.Raised == true, () => null),
            new(medic, "Your Kestrel is clamped on pad 1. On the way, see the commodity exchange: out of here, the first counter on the left.",
                () => exchange.GlobalPosition.DistanceTo(_player.Eyes.GlobalPosition) < 2.6f, () => exchange.GlobalPosition),
            new(medic, "Step up to the counter: buy where a good is cheap, sell where a station is short of it.", () => exchange.User == _player, () => exchange.GlobalPosition, 2f),
            new(medic, "Contracts and ship services are the next counters along. The hangar is through the corridor: board at the gantry by your ship.",
                () => _player.Interior.Ship == ship, () => gantry.GlobalPosition),
            new("DOCK CONTROL", "Kestrel, dock control. Take the pilot seat when you're aboard.", () => _player.State == PlayerCharacter.Mode.Seated, () => seat.GlobalPosition),
            new("DOCK CONTROL", "You're cleared to leave. Release the clamps, K, and take her out of the hangar slowly.",
                () => ship.DockedAt == null && ship.GlobalPosition.DistanceTo(port.GlobalPosition) > 150f, () => null),
            new("DOCK CONTROL", "Now bring her back in: under three metres a second inside the hangar, then clamps on, K.", () => ship.DockedAt == port, () => port.GlobalPosition),
            new("DOCK CONTROL", "Clamps on. Nicely done, Kestrel. You're on your own from here: good flying.", () => true, () => null, 8f),
        };

        _beacon = new Node3D { Name = "BriefingBeacon", TopLevel = true };
        _beacon.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.7f, 0.25f), LightEnergy = 2.5f, OmniRange = 3f });
        _beacon.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.06f, Height = 0.12f },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.7f, 0.25f) },
        });
        AddChild(_beacon);
        // The infirmary's briefing screen, on the wall beside the briefing spot.
        _screen = new WorldScreen { Name = "BriefingScreen", SizeM = new Vector2(1.2f, 0.6f), Resolution = new Vector2I(1200, 600), Position = new Vector3(-20.75f, 1.7f, -90f),
                                    RotationDegrees = new Vector3(0f, 90f, 0f), Paint = Draw };
        hull.AddChild(_screen);
        if (_life?.Crew?.People.FirstOrDefault(n => n.Role == "medic" && n.Activity == Simulation.Stations.Activity.Duty) is { } m) { _briefer = m; _life.Crew.Hold(m, "i_brief"); medic = m.Name.ToUpperInvariant(); }
        _steps = _steps.Select(s => s.Speaker == "MEDIC" ? s with { Speaker = medic } : s).ToArray();
        PlayVoice();
        GD.Print("[briefing] started");
    }

    public override void _Process(double delta)
    {
        if (Finished) return;
        if (!_waved && _briefer is { Arrived: true } medic && _life != null) { _life.Emote(medic, "wave"); _waved = true; } // TD-094: a wave as they reach you
        float dt = (float)delta;
        _time += dt;
        _inStep += dt;
        var step = _steps[StepIndex];
        if (_inStep >= step.MinS && step.Done()) Advance();
        if (_player.Eyes.GlobalPosition.DistanceTo(_station.GlobalPosition) > 30_000f) { GD.Print("[briefing] left behind: ended"); End(); return; }
        if (Finished) return;
        var at = _steps[StepIndex].Beacon();
        _beacon.Visible = at != null;
        if (at is { } p) _beacon.GlobalPosition = p + Vector3.Up * (0.35f + 0.05f * MathF.Sin(_time * 3f));
    }

    /// <summary>On to the next step (also driven by the smoke test).</summary>
    public void Advance()
    {
        _inStep = 0f;
        if (StepIndex == 3 && _briefer != null) { _life?.Crew?.Release(_briefer); _briefer = null; } // back to work once you've left the infirmary
        if (++StepIndex >= _steps.Length) { End(); return; }
        GD.Print($"[briefing] {Speaker}: {Subtitle}");
        _screen.Redraw();
        PlayVoice();
    }

    void End()
    {
        Finished = true;
        if (_voice != null && _voice.Playing) _voice.Stop();
        if (_briefer != null) _life?.Crew?.Release(_briefer);
        _beacon.Visible = false;
        _screen.Redraw();
    }

    void PlayVoice()
    {
        if (Finished || _voice == null || _steps.Length == 0) return;
        string path = $"res://Assets/Audio/Voice/tutorial/{StepIndex:D2}.wav";
        if (!ResourceLoader.Exists(path)) return;
        var stream = GD.Load<AudioStream>(path);
        if (stream == null) return;
        if (_voice.Playing) _voice.Stop();
        _voice.Stream = stream;
        _voice.Play();
    }

    void Draw(Presentation.Cockpit.MfdCanvas c)
    {
        c.DrawRect(new Rect2(0, 0, 1200, 600), new Color(0.01f, 0.03f, 0.05f));
        WorldScreen.Text(c, new Vector2(30, 60), "VEYRA HIGHPORT  PILOT BRIEFING", WorldScreen.Primary, 36);
        if (Finished) { WorldScreen.Text(c, new Vector2(30, 160), "Briefing complete.", WorldScreen.Dim, 30); return; }
        WorldScreen.Text(c, new Vector2(1000, 60), $"{StepIndex + 1}/{StepCount}", WorldScreen.Dim, 28);
        WorldScreen.Text(c, new Vector2(30, 150), Speaker, WorldScreen.Warn, 30);
        c.DrawMultilineString(WorldScreen.MonoFont, new Vector2(30, 210), Subtitle, HorizontalAlignment.Left, 1140, 32, -1, WorldScreen.Primary);
    }
}
