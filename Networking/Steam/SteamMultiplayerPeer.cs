using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using Steamworks;

namespace ByteNOVA.Networking.Steam;

/// <summary>
/// Godot <see cref="MultiplayerPeer"/> over Steam Networking Sockets (TD-077): the host listens on a P2P virtual port,
/// clients connect to the host's Steam identity (NAT traversal and relays are Steam's). Godot's MultiplayerAPI runs on
/// top unchanged. A tiny handshake gives each client its Godot peer id: the client says HELLO with its id, the host
/// answers WELCOME. Every message carries a one-byte kind and the Godot channel.
/// <see cref="LoopbackPair"/> wires a host and a client through Steam's in-process socket pair, for the self-test.
/// </summary>
public partial class SteamMultiplayerPeer : MultiplayerPeerExtension
{
    enum Kind : byte { Data = 0, Hello = 1, Welcome = 2 }
    const int MaxMessage = 512 * 1024;

    readonly bool _server;
    int _uniqueId;
    ConnectionStatus _status;
    HSteamListenSocket _listen = HSteamListenSocket.Invalid;
    readonly Dictionary<HSteamNetConnection, int> _peerOf = new();
    readonly Dictionary<int, HSteamNetConnection> _connOf = new();
    readonly HashSet<HSteamNetConnection> _pending = new();   // connected, no HELLO yet (host) / no WELCOME yet (client)
    readonly Queue<(byte[] Data, int From, int Channel, TransferModeEnum Mode)> _incoming = new();
    readonly IntPtr[] _messages = new IntPtr[64];
    int _target, _channel;
    TransferModeEnum _mode = TransferModeEnum.Reliable;
    bool _refuse;

    /// <summary>Steam id behind each connected Godot peer (host side; diagnostics and the lobby list).</summary>
    public IReadOnlyDictionary<int, HSteamNetConnection> Connections => _connOf;

    SteamMultiplayerPeer(bool server)
    {
        _server = server;
        SteamService.Register(this);
    }

    /// <summary>Listens for clients on virtual port 0. Requires <see cref="SteamService.Init"/>.</summary>
    public static SteamMultiplayerPeer CreateHost()
    {
        var peer = new SteamMultiplayerPeer(true) { _uniqueId = 1, _status = ConnectionStatus.Connected };
        peer._listen = SteamNetworkingSockets.CreateListenSocketP2P(0, 0, null);
        if (peer._listen == HSteamListenSocket.Invalid) throw new InvalidOperationException("Steam refused to open a P2P listen socket");
        return peer;
    }

    /// <summary>Connects to a host by Steam id (the lobby owner).</summary>
    public static SteamMultiplayerPeer CreateClient(CSteamID host)
    {
        var peer = new SteamMultiplayerPeer(false) { _status = ConnectionStatus.Connecting };
        peer._uniqueId = (int)peer.GenerateUniqueId();
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID(host);
        var conn = SteamNetworkingSockets.ConnectP2P(ref identity, 0, 0, null);
        if (conn == HSteamNetConnection.Invalid) throw new InvalidOperationException("Steam refused to start a P2P connection");
        peer._pending.Add(conn);
        return peer;
    }

    /// <summary>A host and a client joined by Steam's in-process socket pair (no network): the self-test path.</summary>
    public static (SteamMultiplayerPeer Host, SteamMultiplayerPeer Client) LoopbackPair()
    {
        var a = new SteamNetworkingIdentity(); var b = new SteamNetworkingIdentity();
        if (!SteamNetworkingSockets.CreateSocketPair(out var hostSide, out var clientSide, false, ref a, ref b))
            throw new InvalidOperationException("Steam could not create a socket pair");
        var host = new SteamMultiplayerPeer(true) { _uniqueId = 1, _status = ConnectionStatus.Connected };
        host._pending.Add(hostSide);
        var client = new SteamMultiplayerPeer(false) { _status = ConnectionStatus.Connecting };
        client._uniqueId = (int)client.GenerateUniqueId();
        client._pending.Add(clientSide);
        client.Send(clientSide, Kind.Hello, 0, BitConverter.GetBytes(client._uniqueId), reliable: true);
        return (host, client);
    }

    /// <summary>A connection's state changed (routed by <see cref="SteamService"/>). Returns true if it was ours.</summary>
    internal bool OnStatusChanged(SteamNetConnectionStatusChangedCallback_t info)
    {
        var conn = info.m_hConn;
        bool ours = _pending.Contains(conn) || _peerOf.ContainsKey(conn) || (_server && info.m_info.m_hListenSocket == _listen && _listen != HSteamListenSocket.Invalid);
        if (!ours) return false;
        switch (info.m_info.m_eState)
        {
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting when _server:
                if (_refuse || SteamNetworkingSockets.AcceptConnection(conn) != EResult.k_EResultOK)
                    SteamNetworkingSockets.CloseConnection(conn, 0, "refused", false);
                else _pending.Add(conn);
                break;
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected when !_server:
                Send(conn, Kind.Hello, 0, BitConverter.GetBytes(_uniqueId), reliable: true);
                break;
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                GD.Print($"[steam] connection closed: {info.m_info.m_eEndReason} {info.m_info.m_szEndDebug}");
                Drop(conn, notify: true);
                SteamNetworkingSockets.CloseConnection(conn, 0, "closed", false);
                break;
        }
        return true;
    }

    void Drop(HSteamNetConnection conn, bool notify)
    {
        _pending.Remove(conn);
        if (_peerOf.Remove(conn, out int id))
        {
            _connOf.Remove(id);
            if (notify) EmitSignal(MultiplayerPeer.SignalName.PeerDisconnected, (long)id);
        }
        if (!_server) _status = ConnectionStatus.Disconnected;
    }

    public override void _Poll()
    {
        SteamService.RunCallbacks();
        foreach (var conn in new List<HSteamNetConnection>(_pending)) Receive(conn);
        foreach (var conn in new List<HSteamNetConnection>(_peerOf.Keys)) Receive(conn);
    }

    void Receive(HSteamNetConnection conn)
    {
        while (true)
        {
            int n = SteamNetworkingSockets.ReceiveMessagesOnConnection(conn, _messages, _messages.Length);
            if (n <= 0) return;
            for (int i = 0; i < n; i++)
            {
                var msg = Marshal.PtrToStructure<SteamNetworkingMessage_t>(_messages[i]);
                var bytes = new byte[msg.m_cbSize];
                if (msg.m_cbSize > 0) Marshal.Copy(msg.m_pData, bytes, 0, msg.m_cbSize);
                bool reliable = (msg.m_nFlags & Constants.k_nSteamNetworkingSend_Reliable) != 0;
                SteamNetworkingMessage_t.Release(_messages[i]);
                Handle(conn, bytes, reliable);
            }
        }
    }

    void Handle(HSteamNetConnection conn, byte[] bytes, bool reliable)
    {
        if (bytes.Length < 2) return; // malformed: ignore
        var kind = (Kind)bytes[0];
        int channel = bytes[1];
        switch (kind)
        {
            case Kind.Hello when _server && _pending.Contains(conn) && bytes.Length == 6:
                int id = BitConverter.ToInt32(bytes, 2);
                if (id <= 1 || _connOf.ContainsKey(id)) { SteamNetworkingSockets.CloseConnection(conn, 0, "bad peer id", false); _pending.Remove(conn); return; }
                _pending.Remove(conn);
                _peerOf[conn] = id;
                _connOf[id] = conn;
                Send(conn, Kind.Welcome, 0, Array.Empty<byte>(), reliable: true);
                EmitSignal(MultiplayerPeer.SignalName.PeerConnected, (long)id);
                break;
            case Kind.Welcome when !_server && _pending.Contains(conn):
                _pending.Remove(conn);
                _peerOf[conn] = 1;
                _connOf[1] = conn;
                _status = ConnectionStatus.Connected;
                EmitSignal(MultiplayerPeer.SignalName.PeerConnected, 1L);
                break;
            case Kind.Data when _peerOf.TryGetValue(conn, out int from):
                var payload = new byte[bytes.Length - 2];
                Buffer.BlockCopy(bytes, 2, payload, 0, payload.Length);
                _incoming.Enqueue((payload, from, channel, reliable ? TransferModeEnum.Reliable : TransferModeEnum.Unreliable));
                break;
        }
    }

    unsafe void Send(HSteamNetConnection conn, Kind kind, int channel, byte[] payload, bool reliable)
    {
        var frame = new byte[payload.Length + 2];
        frame[0] = (byte)kind;
        frame[1] = (byte)Math.Clamp(channel, 0, 255);
        Buffer.BlockCopy(payload, 0, frame, 2, payload.Length);
        int flags = reliable ? Constants.k_nSteamNetworkingSend_ReliableNoNagle : Constants.k_nSteamNetworkingSend_UnreliableNoNagle;
        fixed (byte* p = frame)
            SteamNetworkingSockets.SendMessageToConnection(conn, (IntPtr)p, (uint)frame.Length, flags, out _);
    }

    public override Error _PutPacketScript(byte[] pBuffer)
    {
        if (_status != ConnectionStatus.Connected) return Godot.Error.Unconfigured;
        if (pBuffer.Length + 2 > MaxMessage) return Godot.Error.InvalidParameter;
        bool reliable = _mode == TransferModeEnum.Reliable;
        if (!_server) { if (_connOf.TryGetValue(1, out var host)) Send(host, Kind.Data, _channel, pBuffer, reliable); return Godot.Error.Ok; }
        foreach (var (id, conn) in _connOf)
            if (_target == 0 || _target == id || (_target < 0 && -_target != id)) Send(conn, Kind.Data, _channel, pBuffer, reliable);
        return Godot.Error.Ok;
    }

    public override byte[] _GetPacketScript() => _incoming.Count == 0 ? Array.Empty<byte>() : _incoming.Dequeue().Data;
    public override int _GetAvailablePacketCount() => _incoming.Count;
    public override int _GetPacketPeer() => _incoming.Count == 0 ? 0 : _incoming.Peek().From;
    public override int _GetPacketChannel() => _incoming.Count == 0 ? 0 : _incoming.Peek().Channel;
    public override TransferModeEnum _GetPacketMode() => _incoming.Count == 0 ? TransferModeEnum.Reliable : _incoming.Peek().Mode;
    public override int _GetMaxPacketSize() => MaxMessage - 2;
    public override void _SetTransferChannel(int pChannel) => _channel = pChannel;
    public override int _GetTransferChannel() => _channel;
    public override void _SetTransferMode(TransferModeEnum pMode) => _mode = pMode;
    public override TransferModeEnum _GetTransferMode() => _mode;
    public override void _SetTargetPeer(int pPeer) => _target = pPeer;
    public override bool _IsServer() => _server;
    public override bool _IsServerRelaySupported() => false;
    public override int _GetUniqueId() => _uniqueId;
    public override ConnectionStatus _GetConnectionStatus() => _status;
    public override void _SetRefuseNewConnections(bool pEnable) => _refuse = pEnable;
    public override bool _IsRefusingNewConnections() => _refuse;

    public override void _DisconnectPeer(int pPeer, bool pForce)
    {
        if (!_connOf.TryGetValue(pPeer, out var conn)) return;
        SteamNetworkingSockets.CloseConnection(conn, 0, "disconnected", true);
        Drop(conn, notify: !pForce);
    }

    public override void _Close()
    {
        foreach (var conn in new List<HSteamNetConnection>(_pending)) SteamNetworkingSockets.CloseConnection(conn, 0, "closed", true);
        foreach (var conn in new List<HSteamNetConnection>(_peerOf.Keys)) SteamNetworkingSockets.CloseConnection(conn, 0, "closed", true);
        _pending.Clear(); _peerOf.Clear(); _connOf.Clear(); _incoming.Clear();
        if (_listen != HSteamListenSocket.Invalid) { SteamNetworkingSockets.CloseListenSocket(_listen); _listen = HSteamListenSocket.Invalid; }
        _status = ConnectionStatus.Disconnected;
        SteamService.Unregister(this);
    }
}
