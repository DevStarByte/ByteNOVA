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
    float _walkUntil = -1, _sampleClock, _poseUntil = -1;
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
        else if (what == "walk") { _ownBefore = _sync.OwnCrewLocal ?? Vector3.Zero; _sync.TestMove = new Vector2(0f, -1f); _walkUntil = _time + 1.5f; }
        else if (what == "leave")
        {
            GD.Print($"[net-test] client leaving ({_clientFailures} failure(s))");
            int code = _clientFailures == 0 ? 0 : 1;
            NetSession.Current?.End(null, toMenu: false);
            GetTree().Quit(code);
        }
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
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "effects");
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "pose");
                Next();
                return;
            case 4:
                if (!_reports.Contains("effects") || !_reports.Contains("pose")) return;
                GetNode<PlayerCharacter>("../Player").Crouching = false;
                RpcId(_sync.Crew.Keys.First(), MethodName.Command, "leave");
                Next();
                return;
            case 5:
                if (_sync.Crew.Count > 0 || OS.IsProcessRunning(_clientPid)) return;
                Check(OS.GetProcessExitCode(_clientPid) == 0, "the client left: its crew body is gone on the host and the client process exited cleanly with its own checks passed");
                SpawnClient("hostquit");
                Next();
                return;
            case 6:
                if (_sync.Crew.Count == 0) return;
                if (inStep < 2f) return; // let it settle aboard
                NetSession.Current?.End(null, toMenu: false); // the host quits
                Next();
                return;
            case 7:
                if (OS.IsProcessRunning(_clientPid)) return;
                Check(OS.GetProcessExitCode(_clientPid) == 0, "the host quit: the client went back to the main menu with a message");
                Finish();
                return;
        }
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
        _sampleClock += dt;
        if (_sync.Latest != null && _sampleClock >= 0.25f)
        {
            _sampleClock = 0;
            var p = _sync.RenderedShipPosition;
            RpcId(1, MethodName.ShipSample, _sync.RenderHostTime, p.X, p.Y, p.Z);
        }
        if (_poseUntil > 0)
        {
            bool seen = _sync.CrewBodies.TryGetValue(1, out var hostBody) && hostBody.Pose == SuitBody.Stance.Crouch;
            if (seen || _time >= _poseUntil)
            {
                _poseUntil = -1;
                RpcId(1, MethodName.Report, "pose", seen, "the host's body is the same SuitBody and I see it crouch (pose replicated)");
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
