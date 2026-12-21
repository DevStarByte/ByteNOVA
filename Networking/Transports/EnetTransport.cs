using System;
using ByteNOVA.Networking.Abstractions;
using Godot;

namespace ByteNOVA.Networking.Transports;

/// <summary>Plain ENet over UDP by address: for automated tests on localhost and LAN debugging, not for players.</summary>
public sealed class EnetTransport : INetTransport
{
    public const int DefaultPort = 24597;
    public const int MaxClients = 4;

    readonly int _port;
    ENetMultiplayerPeer? _peer;

    public EnetTransport(int port = DefaultPort) => _port = port;

    public string Name => "ENet";
    public string Status { get; private set; } = "";
    public event Action<MultiplayerPeer>? PeerReady;
    public event Action<string>? Failed;

    public void Host()
    {
        _peer = new ENetMultiplayerPeer();
        var err = _peer.CreateServer(_port, MaxClients);
        if (err != Error.Ok) { Failed?.Invoke($"ENet could not listen on port {_port} ({err})"); return; }
        Status = $"ENET HOST :{_port}";
        PeerReady?.Invoke(_peer);
    }

    public void Join(string target)
    {
        string address = target;
        int port = _port;
        int colon = target.LastIndexOf(':');
        if (colon > 0 && int.TryParse(target[(colon + 1)..], out int p)) { address = target[..colon]; port = p; }
        _peer = new ENetMultiplayerPeer();
        var err = _peer.CreateClient(address, port);
        if (err != Error.Ok) { Failed?.Invoke($"ENet could not connect to {address}:{port} ({err})"); return; }
        Status = $"ENET {address}:{port}";
        PeerReady?.Invoke(_peer);
    }

    public bool Invite() => false;

    public void Shutdown()
    {
        _peer?.Close();
        _peer = null;
    }
}
