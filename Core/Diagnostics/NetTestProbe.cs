using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Automated co-op test over ENet on localhost (TD-077), two real Godot processes. The host (<c>--net-test</c>) starts a
/// client process (<c>--net-test-client=leave</c>) and checks: it connects, its crew body spawns inside the ship, the
/// host's ship movement (across both peers' floating-origin shifts) reaches the client within tolerance, the client's
/// input moves only its own body, and a client leaving is removed cleanly. Then a second client
/// (<c>--net-test-client=hostquit</c>) must land back in the main menu with a message when the host ends the session.
/// Exit code 0 = pass. Lives at /root/Main/NetTestProbe on both peers (its RPCs need the same path).
/// </summary>
public partial class NetTestProbe : Node
{
    const float Timeout = 90f;
    NetSync _sync = null!;
    Gameplay.Combat.CombatWorld _combat = null!;
    ShipController _ship = null!;
    bool _host;
    bool _pass = true;
    float _time, _stepStart;
    int _step;
    int _clientPid = -1;
    readonly List<(double T, UniversePosition P)> _history = new();
    readonly List<double> _errors = new();
    readonly HashSet<string> _reports = new();
    Vector3 _avatarBefore, _playerBefore;

    // client
    Vector3 _ownBefore;
    float _sitAt = -1, _walkUntil = -1, _sampleClock, _poseUntil = -1, _waveUntil = -1;
    int _clientFailures;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _sync = GetNode<NetSync>("../NetSync");
        _ship = GetNode<ShipController>("../PlayerShip");
        _combat = GetNode<Gameplay.Combat.CombatWorld>("../CombatWorld");
        _host = NetSession.IsHost;
        if (_host) SpawnClient("leave");
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        if (!ok) { if (_host) _pass = false; else _clientFailures++; }
    }

    void SpawnClient(string mode)
    {
        int port = int.TryParse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--net-test="))?["--net-test=".Length..], out int p) ? p : Networking.Transports.EnetTransport.DefaultPort;
        var args = new[] { "--headless", "--path", ProjectSettings.GlobalizePath("res://"), "--", $"--join-enet=127.0.0.1:{port}", $"--net-test-client={mode}" };
        _clientPid = OS.CreateProcess(OS.GetExecutablePath(), args);
        GD.Print($"[net-test] started client ({mode}), pid {_clientPid}");
    }

    // ------------------------------------------------------------------ RPCs

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Command(string what)
    {
        if (_host) return;
        if (what == "effects")
            RpcId(1, MethodName.Report, "effects", _sync.MostRoundsSeen > 0 && _sync.EffectsReceived > 0,
                  $"I saw the host's gunfire ({_sync.MostRoundsSeen} rounds in flight at once) and {_sync.EffectsReceived} impact effect(s)");
        else if (what == "pose") _poseUntil = _time + 5f; // watch for the host's crouch to arrive (TD-082)
        else if (what == "wave") _waveUntil = _time + 4f; // and for the host's wave (TD-094)
        else if (what == "stand") _sync.SendPress("interact");
        else if (what == "sit") _sitAt = _time + 0.6f; // once the body's new place has reached us
        else if (what == "aim") _sync.TestTurret = (1.2f, 0.3f, true);
        else if (what == "seat")
        {
            var seat = _sync.OwnSeat;
            var turret = _sync.Latest?.Turrets.FirstOrDefault();
            bool petrel = _sync.Ship.State.Definition.Id == "petrel_gs1" && _sync.Ship.NetPuppet && _sync.Ship.Visible;
            RpcId(1, MethodName.Report, "seat", petrel && seat is Gameplay.Interaction.TurretSeat && turret is { } t && MathF.Abs(t.Yaw - 1.2f) < 0.05f,
                  $"the shared ship is now my Petrel puppet; the host seats me at the turret ({seat?.Name}) and its yaw reads {turret?.Yaw:F2} rad");
        }
        else if (what == "unaim") _sync.TestTurret = null;
        else if (what == "power") _sync.SendPress("power_first_shields");
        else if (what == "walk") { _ownBefore = _sync.OwnCrewLocal ?? Vector3.Zero; _sync.TestMove = new Vector2(0f, -1f); _walkUntil = _time + 1.5f; }
        else if (what == "leave")
        {
            GD.Print($"[net-test] client leaving ({_clientFailures} failure(s))");
            int code = _clientFailures == 0 ? 0 : 1;
            NetSession.Current?.End(null, toMenu: false);
            GetTree().Quit(code);
        }
    }

    /// <summary>
    /// Client: the host's body as this client draws it: its helmet fully rendered (not shadow-only, on a layer the camera sees),
    /// and nothing of the peer's on the first-person layer (that layer is the local wearer's own body, rim and visor).
    /// </summary>
    void ReportHelmet(SuitBody peer)
    {
        var cam = GetViewport().GetCamera3D();
        uint seenLayers = cam?.CullMask ?? 1u;
        var meshes = peer.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
        var helmet = meshes.Where(m => m.GetParent()?.Name == "Helmet").ToList();
        bool helmetDrawn = helmet.Count > 0 && helmet.All(m => m.IsVisibleInTree() && m.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly && (m.Layers & seenLayers) != 0);
        var stray = meshes.Where(m => (m.Layers & FirstPersonBody.ViewLayer) != 0).Select(m => m.GetPath().ToString()).ToList();
        foreach (var m in helmet) GD.Print($"[net-test] peer helmet part {m.Name}: visible {m.IsVisibleInTree()}, shadow {m.CastShadow}, layers {m.Layers:X}");
        RpcId(1, MethodName.Report, "helmet", helmetDrawn && stray.Count == 0,
              $"the host's helmet is drawn ({helmet.Count} parts, visible, not shadow-only, on a layer my camera renders) and none of its parts are on the first-person layer{(stray.Count > 0 ? $" (stray: {string.Join(", ", stray.Take(3))})" : "")}");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Report(string name, bool ok, string detail)
    {
        if (!_host) return;
        _reports.Add(name);
        Check(ok, $"client reports: {detail}");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    void ShipSample(double hostTime, double x, double y, double z)
    {
        if (!_host || _step != 2) return;
        // Host position at that host time, from the history (linear between physics ticks).
        int i = _history.FindIndex(h => h.T >= hostTime);
        if (i <= 0) return;
        var (t0, p0) = _history[i - 1];
        var (t1, p1) = _history[i];
        double f = t1 > t0 ? (hostTime - t0) / (t1 - t0) : 1;
        double dx = p0.X + (p1.X - p0.X) * f - x, dy = p0.Y + (p1.Y - p0.Y) * f - y, dz = p0.Z + (p1.Z - p0.Z) * f - z;
        _errors.Add(Math.Sqrt(dx * dx + dy * dy + dz * dz));
    }

    // ------------------------------------------------------------------ host script

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_host) HostStep();
        else ClientStep((float)delta);
    }

    void Next() { _step++; _stepStart = _time; }

    void HostStep()
    {
        if (NetSession.Current != null) _history.Add((_sync.HostTime, WorldOrigin.ToUniverse(_ship.GlobalPosition)));
        if (_history.Count > 4000) _history.RemoveAt(0);
        float inStep = _time - _stepStart;
        if (inStep > Timeout) { Check(false, $"step {_step} timed out"); Finish(); return; }
        switch (_step)
        {
            case 0: // client connects and boards
                if (_sync.Crew.Count == 0 || !_reports.Contains("spawned")) return;
                var avatar = _sync.Crew.Values.First();
                var cabin = _ship.State.Definition.Cabin!;
                var local = avatar.ShipLocal;
                Check(local.X > cabin.Min[0] && local.X < cabin.Max[0] && local.Z > cabin.Min[2] && local.Z < cabin.Max[2],
                      $"the client connected and its crew body spawned inside the host's ship (ship-local {local})");
                _ship.DockedAt?.Toggle(_ship); // a fresh game starts clamped in Highport's hangar: release it,
                _ship.GlobalPosition += Vector3.Up * 20_000f; // and fly the test in open space above the orbital plane, not into the station
                _ship.ResetPhysicsInterpolation();
                _ship.FlightAssist = false;
                _ship.LinearVelocity = -_ship.GlobalBasis.Z * 2000f; // 8 km in 4 s: both peers shift their floating origin
                Next();
                return;
            case 1: // let the client's buffer fill with the motion
                if (inStep < 0.5f) return;
                _errors.Clear();
                Next();
                return;
            case 2:
                if (inStep < 4f) return;
                _ship.LinearVelocity = Vector3.Zero;
                double worst = _errors.Count == 0 ? double.MaxValue : _errors.Max();
                Check(!_ship.State.Destroyed && _errors.Count >= 8 && worst < 1.0,
                      $"the ship's movement (2 km/s, 8 km, floating-origin shifts on both peers) reaches the client: {_errors.Count} samples, worst error {worst:F3} m");
                _combat.SetFiring(_ship, true); // the host shoots, and takes a hit: crew must see both
                _ship.State.ApplyHit(new System.Numerics.Vector3(0f, 0f, -6f), 20f);
                _avatarBefore = _sync.Crew.Values.First().ShipLocal;
                var player = GetNode<PlayerCharacter>("../Player");
                _playerBefore = player.Interior.ToShipLocal(player.GlobalPosition); // in its own grid (a station deck orbits)
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "walk");
                Next();
                return;
            case 3:
                if (inStep < 2.5f || !_reports.Contains("walked")) return;
                float moved = _sync.Crew.Values.First().ShipLocal.DistanceTo(_avatarBefore);
                var hostPlayer = GetNode<PlayerCharacter>("../Player");
                float hostMoved = hostPlayer.Interior.ToShipLocal(hostPlayer.GlobalPosition).DistanceTo(_playerBefore);
                var hp = GetNode<PlayerCharacter>("../Player");
                _combat.SetFiring(_ship, false);
                Check(moved > 1f && hostMoved < 0.01f, $"client input moves only its own body (crew moved {moved:F2} m, host's player {hostMoved:F3} m on {hp.Interior.Host.Name}'s deck)");
                hp.Crouching = true; // TD-082: the client must see the host's body crouch
                if (!hp.Profile.OwnedSuits.Contains("eva_rig")) hp.Profile.OwnedSuits.Add("eva_rig");
                hp.Wear("eva_rig"); // TD-088: and in the suit the host changed into
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "effects");
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "pose");
                var waved = hp.Body!.Emotes.TryPlay(EmoteLibrary.Catalog["wave"]);
                Check(waved == Simulation.Crew.EmoteBlock.None, $"the host can wave (rules: {waved})");
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "wave");
                Next();
                return;
            case 4: // the host switches to the Petrel (TD-086): crew come aboard it
                if (!_reports.Contains("effects") || !_reports.Contains("pose") || !_reports.Contains("helmet") || !_reports.Contains("wave")) return;
                {
                    // The other way round: the client's avatar as the host draws it.
                    var avatarBody = _sync.Crew.Values.First().Body;
                    var parts = avatarBody.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
                    var shell = parts.Where(m => m.GetParent()?.Name == "Helmet").ToList();
                    uint mask = GetViewport().GetCamera3D()?.CullMask ?? 1u;
                    Check(shell.Count > 0 && shell.All(m => m.IsVisibleInTree() && m.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly && (m.Layers & mask) != 0)
                          && parts.All(m => (m.Layers & FirstPersonBody.ViewLayer) == 0),
                          $"the client's helmet is drawn on the host too ({shell.Count} parts) and none of the avatar is on the first-person layer");
                }
                GetNode<PlayerCharacter>("../Player").Crouching = false;
                GetNode<PlayerCharacter>("../Player").Wear(Simulation.Crew.SuitCatalog.StarterSuit);
                var swap = GetNode<PlayerShipSwap>("../ShipSwap");
                _petrel = swap.Hull("petrel_gs1")!;
                _petrel.GlobalTransform = _ship.GlobalTransform;
                _petrel.LinearVelocity = Vector3.Zero;
                swap.Board(_petrel);
                _ship = _petrel;
                Next();
                return;
            case 5: // walk the crew body to the turret seat and sit down through the client's interact
                if (inStep < 1f) return;
                Crew.Player.GlobalPosition = _petrel.GetNode<ShipInterior>("Hull").ToProxy(new Vector3(0f, 2.95f, -3.9f));
                RpcId(Crew.PeerId, MethodName.Command, "sit");
                Next();
                return;
            case 6:
                if (Crew.Seat is not Gameplay.Interaction.TurretSeat) return;
                _combat.ShipEventRaised += CountTurret;
                RpcId(Crew.PeerId, MethodName.Command, "aim");
                Next();
                return;
            case 7:
                if (inStep < 3f) return;
                var turret = _petrel.State.Turrets.Single();
                Check(MathF.Abs(turret.Yaw - 1.2f) < 0.01f && MathF.Abs(turret.Pitch - 0.3f) < 0.01f && _turretShots > 5,
                      $"the client's gunner trains the host's turret (yaw {turret.Yaw:F2}, pitch {turret.Pitch:F2}) and fires it ({_turretShots} rounds)");
                RpcId(Crew.PeerId, MethodName.Command, "seat");
                Next();
                return;
            case 8:
                if (!_reports.Contains("seat")) return;
                RpcId(Crew.PeerId, MethodName.Command, "unaim");
                RpcId(Crew.PeerId, MethodName.Command, "stand");
                Next();
                return;
            case 9:
                if (Crew.Seat != null) return;
                int shots = _turretShots;
                Check(_petrel.GetNode<Gameplay.Interaction.TurretSeat>("TurretSeat").Occupant == null, "standing up frees the turret seat");
                Crew.Player.GlobalPosition = _petrel.GetNode<ShipInterior>("Hull").ToProxy(new Vector3(0.85f, 0.45f, -11.6f));
                RpcId(Crew.PeerId, MethodName.Command, "sit");
                _shotsAtStand = shots;
                Next();
                return;
            case 10:
                if (Crew.Seat?.Role != Simulation.Ships.StationRole.CoPilot) return;
                RpcId(Crew.PeerId, MethodName.Command, "power");
                Next();
                return;
            case 11:
                if (inStep < 1f) return;
                Check(_petrel.State.PowerOrder[1] == Simulation.Ships.PowerTier.Shields && _turretShots <= _shotsAtStand + 2,
                      "the client takes the co-pilot seat and sets the power order; the turret stopped firing when the gunner left");
                _combat.ShipEventRaised -= CountTurret;
                RpcId(Crew.PeerId, MethodName.Command, "leave");
                _step = 12;
                _stepStart = _time;
                return;
            case 12:
                if (_sync.Crew.Count > 0 || OS.IsProcessRunning(_clientPid)) return;
                Check(OS.GetProcessExitCode(_clientPid) == 0, "the client left: its crew body is gone on the host and the client process exited cleanly with its own checks passed");
                SpawnClient("hostquit");
                Next();
                return;
            case 13:
                if (_sync.Crew.Count == 0) return;
                if (inStep < 2f) return; // let it settle aboard
                NetSession.Current?.End(null, toMenu: false); // the host quits
                Next();
                return;
            case 14:
                if (OS.IsProcessRunning(_clientPid)) return;
                Check(OS.GetProcessExitCode(_clientPid) == 0, "the host quit: the client went back to the main menu with a message");
                Finish();
                return;
        }
    }

    ShipController _petrel = null!;
    int _turretShots, _shotsAtStand;
    RemotePlayer Crew => _sync.Crew.Values.First();
    void CountTurret(ShipController ship, Simulation.Ships.ShipEvent e)
    {
        if (ship == _petrel && e.Kind == Simulation.Ships.ShipEventKind.WeaponFired && e.Slot == "weapon_turret") _turretShots++;
    }

    void Finish()
    {
        if (_clientPid > 0 && OS.IsProcessRunning(_clientPid)) OS.Kill(_clientPid);
        GD.Print(_pass ? "NET TEST PASSED" : "NET TEST FAILED");
        NetSession.Current?.End(null, toMenu: false);
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    // ------------------------------------------------------------------ client script

    void ClientStep(float dt)
    {
        if (NetSession.Current == null) return;
        if (_time > 120f) { GD.Print("[net-test] client timed out"); GetTree().Quit(2); return; }
        if (!_reported && _sync.OwnCrewLocal is { } own)
        {
            _reported = true;
            var cabin = _ship.State.Definition.Cabin!;
            bool inside = own.X > cabin.Min[0] && own.X < cabin.Max[0] && own.Z > cabin.Min[2] && own.Z < cabin.Max[2];
            bool view = _ship.NetPuppet && !GetNode<Node3D>("../Player").Visible;
            RpcId(1, MethodName.Report, "spawned", inside && view, $"own crew body spawned inside the ship (ship-local {own}), the ship is a network puppet");
        }
        if (_sitAt > 0 && _time >= _sitAt) // look at the nearest seat, then press the key
        {
            _sitAt = -1;
            var here = _sync.OwnCrewLocal ?? Vector3.Zero;
            var toShip = _sync.Ship.GlobalTransform.AffineInverse();
            _sync.LookAt(toShip * _sync.Ship.GetChildren().OfType<Gameplay.Interaction.PilotSeat>().MinBy(s => (toShip * s.GlobalPosition).DistanceTo(here))!.GlobalPosition);
            _sync.SendPress("interact");
        }
        _sampleClock += dt;
        if (_sync.Latest != null && _sampleClock >= 0.25f)
        {
            _sampleClock = 0;
            var p = _sync.RenderedShipPosition;
            RpcId(1, MethodName.ShipSample, _sync.RenderHostTime, p.X, p.Y, p.Z);
        }
        if (_poseUntil > 0)
        {
            bool seen = _sync.CrewBodies.TryGetValue(1, out var hostBody) && hostBody.Pose == SuitBody.Stance.Crouch && hostBody.Suit.Id == "eva_rig";
            if (seen || _time >= _poseUntil)
            {
                _poseUntil = -1;
                RpcId(1, MethodName.Report, "pose", seen, "the host's body is the same SuitBody and I see it crouch in the EV-7 rig it changed into (pose and suit replicated)");
            }
            if (_poseUntil < 0 && _sync.CrewBodies.TryGetValue(1, out var peer)) ReportHelmet(peer);
        }
        if (_waveUntil > 0)
        {
            bool seen = _sync.CrewBodies.TryGetValue(1, out var waver) && waver.EmotePlaying && waver.Emote?.Id == "wave";
            if (seen || _time >= _waveUntil)
            {
                _waveUntil = -1;
                RpcId(1, MethodName.Report, "wave", seen, $"I see the host wave (its body plays the replicated emote, {waver?.EmoteElapsed:F2} s in)");
            }
        }
        if (_walkUntil > 0 && _time >= _walkUntil)
        {
            _sync.TestMove = Vector2.Zero;
            if (_time >= _walkUntil + 1f)
            {
                _walkUntil = -1;
                float moved = (_sync.OwnCrewLocal ?? _ownBefore).DistanceTo(_ownBefore);
                RpcId(1, MethodName.Report, "walked", moved > 1f, $"walking moved my own body {moved:F2} m as the host saw it");
            }
        }
    }
    bool _reported;
}
