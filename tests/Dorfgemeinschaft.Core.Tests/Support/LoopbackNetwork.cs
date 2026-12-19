using System.Collections.Generic;
using Dorfgemeinschaft.Net;

namespace Dorfgemeinschaft.Core.Tests.Support;

/// <summary>In-memory stand-in for a real transport: one host end and any number of client ends.</summary>
internal sealed class LoopbackNetwork
{
    private readonly Dictionary<int, End> clients = new();
    private int nextPeer = 1;

    public LoopbackNetwork() => Host = new End(this, isHost: true, peer: 0);

    public End Host { get; }

    public End Connect()
    {
        var peer = nextPeer++;
        var client = new End(this, isHost: false, peer);
        clients.Add(peer, client);
        Host.Events.Enqueue(new TransportEvent(TransportEventKind.Connected, peer));
        client.Events.Enqueue(new TransportEvent(TransportEventKind.Connected, 0));
        return client;
    }

    internal sealed class End : INetTransport
    {
        private readonly LoopbackNetwork network;
        private readonly bool isHost;
        private readonly int peer;

        public End(LoopbackNetwork network, bool isHost, int peer)
        {
            this.network = network;
            this.isHost = isHost;
            this.peer = peer;
        }

        public Queue<TransportEvent> Events { get; } = new();

        public List<byte[]> Sent { get; } = new();

        /// <summary>False once either side closed this connection.</summary>
        public bool IsConnected => isHost || network.clients.ContainsKey(peer);

        public bool TryDequeue(out TransportEvent transportEvent) => Events.TryDequeue(out transportEvent);

        public void Send(int target, byte[] packet)
        {
            Sent.Add(packet);
            if (isHost)
            {
                if (network.clients.TryGetValue(target, out var client))
                {
                    client.Events.Enqueue(new TransportEvent(TransportEventKind.Packet, 0, packet));
                }
            }
            else if (network.clients.ContainsKey(peer))
            {
                network.Host.Events.Enqueue(new TransportEvent(TransportEventKind.Packet, peer, packet));
            }
        }

        /// <summary>Sends raw bytes as this client, bypassing the session (for hostile input).</summary>
        public void SendRaw(byte[] packet) =>
            network.Host.Events.Enqueue(new TransportEvent(TransportEventKind.Packet, peer, packet));

        public void Disconnect(int target)
        {
            var clientPeer = isHost ? target : peer;
            if (!network.clients.Remove(clientPeer, out var client))
            {
                return;
            }

            // The side that closes does not get an event; the other side does.
            if (isHost)
            {
                client.Events.Enqueue(new TransportEvent(TransportEventKind.Disconnected, 0));
            }
            else
            {
                network.Host.Events.Enqueue(new TransportEvent(TransportEventKind.Disconnected, clientPeer));
            }
        }

        public void Dispose()
        {
        }
    }
}
