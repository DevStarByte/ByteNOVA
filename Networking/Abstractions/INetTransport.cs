using System;
using Godot;

namespace ByteNOVA.Networking.Abstractions;

/// <summary>
/// How peers find and reach each other (TD-077). A transport hands over a ready <see cref="MultiplayerPeer"/>; from then
/// on gameplay only sees Godot's MultiplayerAPI. Steam (lobby + P2P) is the real path; ENet (address) exists for
/// automated tests and LAN debugging. Gameplay never calls Steam directly.
/// </summary>
public interface INetTransport
{
    string Name { get; }
    /// <summary>One line for the HUD/menu: lobby id, address, or what went wrong.</summary>
    string Status { get; }
    /// <summary>The peer is ready to install (host: listening; client: connecting).</summary>
    event Action<MultiplayerPeer>? PeerReady;
    event Action<string>? Failed;
    void Host();
    /// <param name="target">ENet: "address[:port]"; Steam: a lobby id.</param>
    void Join(string target);
    /// <summary>Lets friends join (Steam: the overlay's invite dialog). False if the transport can't.</summary>
    bool Invite();
    /// <summary>Who a connected peer is, as the transport itself vouches for it ("steam:&lt;id&gt;"); null if it can't tell (ENet).</summary>
    string? IdentityOf(long peer) => null;
    void Shutdown();
}
