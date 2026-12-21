using System;
using System.Linq;
using ByteNOVA.Networking.Replication;
using ByteNOVA.Networking.Steam;
using Godot;
using Steamworks;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// <c>--steam-selftest</c> (TD-077): what one machine with one Steam account can prove, step by step in the log.
/// 1. SteamAPI starts as Spacewar (AppID 480). 2. Steam's relay network (used for P2P through NAT) becomes available.
/// 3. A friends-only lobby is created, tagged as ByteNOVA, and its id logged (what a friend joins).
/// 4. Two Godot MultiplayerAPIs (host and client) are joined by <see cref="SteamMultiplayerPeer"/> over Steam's socket
///    pair, and real <see cref="ShipSnapshot"/> replication RPCs (unreliable, 40 of them) plus reliable RPCs both ways
///    go through it and decode identically. 5. Informational: a P2P connection to our own Steam id (Steam may refuse;
///    two accounts on two machines are the real test, see README).
/// Exit code 0 = steps 1–4 passed. Run it on both PCs before a two-machine session.
/// </summary>
public partial class SteamSelfTest : Node
{
    int _step;
    float _time, _stepStart;
    bool _pass = true;
    CallResult<LobbyCreated_t>? _created;
    CSteamID _lobby = CSteamID.Nil;
    SceneMultiplayer? _hostApi, _clientApi;
    SteamMultiplayerPeer? _hostPeer, _clientPeer;
    SelfTestProbe? _hostProbe, _clientProbe;
    ShipSnapshot _sent = null!;
    HSteamNetConnection _selfConn = HSteamNetConnection.Invalid;
    HSteamListenSocket _selfListen = HSteamListenSocket.Invalid;

    void Log(string text) => GD.Print($"[steam-selftest] {text}");
    void Check(bool ok, string what) { Log($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) _pass = false; }
    void Next() { _step++; _stepStart = _time; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Log("starting");
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        SteamService.RunCallbacks();
        float inStep = _time - _stepStart;
        switch (_step)
        {
            case 0:
                bool ok = SteamService.Init();
                Check(ok, ok ? $"SteamAPI initialised: AppID {SteamUtils.GetAppID()}, user {SteamFriends.GetPersonaName()}, Steam id {SteamUser.GetSteamID()}"
                             : $"SteamAPI failed to initialise: {SteamService.Error}");
                if (!ok) { Finish(); return; }
                Check(SteamUtils.GetAppID().m_AppId == SteamService.DevAppId, "running as Spacewar (480), the shared development AppID");
                Next();
                return;
            case 1:
                var avail = SteamNetworkingUtils.GetRelayNetworkStatus(out var relay);
                if (avail != ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current && inStep < 15f) return;
                Check(avail == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current,
                      $"Steam relay network: {avail} ({relay.m_debugMsg}) after {inStep:F1} s");
                _created = CallResult<LobbyCreated_t>.Create((r, io) =>
                {
                    if (io || r.m_eResult != EResult.k_EResultOK) { Check(false, $"lobby creation failed: {r.m_eResult}"); _lobby = new CSteamID(1); return; }
                    _lobby = new CSteamID(r.m_ulSteamIDLobby);
                    SteamMatchmaking.SetLobbyData(_lobby, SteamTransport.GameKey, SteamTransport.GameValue);
                });
                _created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, SteamTransport.MaxMembers));
                Next();
                return;
            case 2:
                if (_lobby == CSteamID.Nil && inStep < 15f) return;
                if (_lobby.m_SteamID > 1)
                    Check(SteamMatchmaking.GetLobbyData(_lobby, SteamTransport.GameKey) == SteamTransport.GameValue && SteamMatchmaking.GetNumLobbyMembers(_lobby) == 1,
                          $"friends-only lobby created: id {_lobby.m_SteamID}, tagged game=bytenova, 1 member (you)");
                else if (_lobby == CSteamID.Nil) Check(false, "lobby creation timed out");
                StartLoopback();
                Next();
                return;
            case 3:
                if ((_clientPeer!.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Connected || _hostProbe!.ConnectedPeers == 0) && inStep < 10f) return;
                Check(_clientPeer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected && _hostProbe!.ConnectedPeers == 1,
                      $"Godot MultiplayerAPI host and client connected through SteamMultiplayerPeer over a Steam socket pair (client peer id {_clientPeer.GetUniqueId()})");
                _sent = SampleSnapshot();
                Next();
                return;
            case 4:
                if (inStep < 2f) { if (Engine.GetProcessFrames() % 3 == 0) _hostProbe!.SendSnapshot(_clientPeer!.GetUniqueId(), _sent.Encode(), _hostProbe.Sent++ < 40); return; }
                Check(_clientProbe!.Received >= 36 && _clientProbe.Mismatches == 0,
                      $"snapshot replication over Steam: {_clientProbe.Received} of 40 unreliable snapshot RPCs arrived, all decoded identically ({_sent.Encode().Length} bytes each)");
                _clientProbe.SendInput();
                _hostProbe!.SendReliable(_clientPeer!.GetUniqueId());
                Next();
                return;
            case 5:
                if ((_hostProbe!.InputsReceived == 0 || !_clientProbe!.ReliableReceived) && inStep < 5f) return;
                Check(_hostProbe.InputsReceived == 1 && _hostProbe.InputSender == _clientPeer!.GetUniqueId() && _clientProbe!.ReliableReceived,
                      "reliable RPCs both ways: client input reached the host with the right sender id; host message reached the client");
                StartSelfP2P();
                Next();
                return;
            case 6:
                var state = _selfConn == HSteamNetConnection.Invalid ? ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_None
                    : SteamNetworkingSockets.GetConnectionInfo(_selfConn, out var info) ? info.m_eState : ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_None;
                if (state is ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting or ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_FindingRoute && inStep < 8f) return;
                Log($"INFO  P2P connection to our own Steam id: {state} (one account can't really connect to itself; the two-machine test covers real P2P)");
                Finish();
                return;
        }
    }

    void StartLoopback()
    {
        (_hostPeer, _clientPeer) = SteamMultiplayerPeer.LoopbackPair();
        var hostBranch = new Node { Name = "SteamHost" };
        var clientBranch = new Node { Name = "SteamClient" };
        AddChild(hostBranch);
        AddChild(clientBranch);
        hostBranch.AddChild(_hostProbe = new SelfTestProbe { Name = "Probe" });
        clientBranch.AddChild(_clientProbe = new SelfTestProbe { Name = "Probe" });
        _hostApi = new SceneMultiplayer { ServerRelay = false };
        _clientApi = new SceneMultiplayer { ServerRelay = false };
        GetTree().SetMultiplayer(_hostApi, hostBranch.GetPath());
        GetTree().SetMultiplayer(_clientApi, clientBranch.GetPath());
        _hostApi.PeerConnected += _ => _hostProbe.ConnectedPeers++;
        _hostApi.MultiplayerPeer = _hostPeer;
        _clientApi.MultiplayerPeer = _clientPeer;
    }

    void StartSelfP2P()
    {
        _selfListen = SteamNetworkingSockets.CreateListenSocketP2P(7, 0, null);
        var me = new SteamNetworkingIdentity();
        me.SetSteamID(SteamUser.GetSteamID());
        _selfConn = SteamNetworkingSockets.ConnectP2P(ref me, 7, 0, null);
    }

    static ShipSnapshot SampleSnapshot()
    {
        var s = new ShipSnapshot
        {
            HostTimeS = 123.45, SystemTimeS = 98765.4321, Position = new[] { 3.9e11, -1234.5, 6.7e8 }, Rotation = new[] { 0.1f, 0.2f, 0.3f, 0.927f },
            Velocity = new[] { 1f, 2f, -2000f }, AngularVelocity = new[] { 0.01f, 0f, -0.02f }, Hull = 812f, Shield = 240f, Capacitor = 2.9e5f,
            Propellant = 3500f, TemperatureK = 301f, PowerSupplyW = 2e6f, TierDemandW = new[] { 2e4f, 1.2e6f, 4e5f, 5e4f }, PowerOrder = new byte[] { 0, 2, 1, 3 },
            Mode = 1, FlightAssist = true, Docked = false, ZoneAirKg = new[] { 13.2f, 58.9f }, DoorOpenFraction = new[] { 1f },
        };
        s.Crew.Add(new ShipSnapshot.CrewEntry(1, 0f, -0.05f, -4.6f, 0f, true));
        s.Crew.Add(new ShipSnapshot.CrewEntry(123456789, 0.4f, -0.05f, 1.2f, 1.57f, true));
        s.Ships.Add(new ShipSnapshot.ShipEntry(7, 3.9e11 + 2000, -1234.5, 6.7e8 - 24000, 0f, 1f, 0f, 0f));
        return s;
    }

    void Finish()
    {
        if (_selfConn != HSteamNetConnection.Invalid) SteamNetworkingSockets.CloseConnection(_selfConn, 0, "done", false);
        if (_selfListen != HSteamListenSocket.Invalid) SteamNetworkingSockets.CloseListenSocket(_selfListen);
        if (_hostApi != null) _hostApi.MultiplayerPeer = null;
        if (_clientApi != null) _clientApi.MultiplayerPeer = null;
        _hostPeer?.Close();
        _clientPeer?.Close();
        if (_lobby.m_SteamID > 1) SteamMatchmaking.LeaveLobby(_lobby);
        Log(_pass ? "STEAM SELFTEST PASSED" : "STEAM SELFTEST FAILED");
        SetProcess(false);
        if (OS.GetCmdlineUserArgs().Contains("--steam-selftest")) GetTree().Quit(_pass ? 0 : 1);
    }
}

/// <summary>The self-test's RPC endpoint, present at the same relative path in the host and the client branch.</summary>
public partial class SelfTestProbe : Node
{
    public int ConnectedPeers, Sent, Received, Mismatches, InputsReceived;
    public long InputSender;
    public bool ReliableReceived;
    byte[]? _expected;

    public void SendSnapshot(long to, byte[] data, bool send) { _expected ??= data; if (send) RpcId(to, MethodName.Snapshot, data); }
    public void SendInput() => RpcId(1, MethodName.Input, 7u, 0f, -1f, 0.5f, false);
    public void SendReliable(long to) => RpcId(to, MethodName.Hello, "welcome aboard");

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, TransferChannel = 2)]
    void Snapshot(byte[] data)
    {
        Received++;
        try
        {
            var decoded = ShipSnapshot.Decode(data);
            if (!decoded.Encode().SequenceEqual(data) || decoded.Ships.Count != 1 || decoded.Crew.Count != 2) Mismatches++;
        }
        catch (System.IO.InvalidDataException) { Mismatches++; }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Input(uint seq, float x, float z, float yaw, bool jump) { InputsReceived++; InputSender = Multiplayer.GetRemoteSenderId(); }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Hello(string text) => ReliableReceived = text == "welcome aboard";
}
