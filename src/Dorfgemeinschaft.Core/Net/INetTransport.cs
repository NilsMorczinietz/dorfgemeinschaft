using System;

namespace Dorfgemeinschaft.Net;

public enum TransportEventKind
{
    Connected,
    Disconnected,
    Packet,
}

/// <summary>Something that happened on the transport, handed to the session on the game's main thread.</summary>
public readonly struct TransportEvent
{
    public TransportEvent(TransportEventKind kind, int peer, byte[]? packet = null)
    {
        Kind = kind;
        Peer = peer;
        Packet = packet;
    }

    public TransportEventKind Kind { get; }

    /// <summary>On the host: the connection number of a client (1, 2, …). On a client: always 0, the host.</summary>
    public int Peer { get; }

    public byte[]? Packet { get; }
}

/// <summary>
/// Reliable, ordered delivery of small packets between a host and its clients. The session logic
/// only knows this interface; TCP (development) and Steam (real play) implement it.
/// </summary>
public interface INetTransport : IDisposable
{
    /// <summary>Next pending event, if any. Never blocks.</summary>
    bool TryDequeue(out TransportEvent transportEvent);

    void Send(int peer, byte[] packet);

    void Disconnect(int peer);
}
