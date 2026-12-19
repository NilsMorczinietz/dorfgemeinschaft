using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Dorfgemeinschaft.Net;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// Development transport: TCP between game instances on the same machine. It binds and connects
/// to the loopback address only, so nothing is reachable from the network. Real games will use
/// Steam instead (same <see cref="INetTransport"/>).
/// Frames are a 2-byte big-endian length followed by that many bytes (1 to MaxPacketSize).
/// Socket work happens on background threads; the session only sees the event queue.
/// </summary>
internal sealed class TcpTransport : INetTransport
{
    private const int MaxConnections = MessageCodec.MaxPlayers;
    private const int MaxQueuedEvents = 4096;
    private const int SendTimeoutMs = 2000;
    private const int ConnectAttempts = 240;
    private const int ConnectRetryMs = 500;

    private readonly ConcurrentQueue<TransportEvent> events = new ConcurrentQueue<TransportEvent>();
    private readonly object gate = new object();
    private readonly Dictionary<int, Connection> connections = new Dictionary<int, Connection>();
    private TcpListener? listener;
    private int nextPeer = 1;
    private volatile bool disposed;

    private TcpTransport()
    {
    }

    /// <summary>Host side: accepts connections on 127.0.0.1:<paramref name="port"/>. Throws if the port is taken.</summary>
    public static TcpTransport Listen(int port)
    {
        var transport = new TcpTransport { listener = new TcpListener(IPAddress.Loopback, port) };
        transport.listener.Start();
        StartThread("accept", transport.AcceptLoop);
        return transport;
    }

    /// <summary>Client side: connects to 127.0.0.1:<paramref name="port"/>, retrying while the host is still starting.</summary>
    public static TcpTransport Connect(int port)
    {
        var transport = new TcpTransport();
        StartThread("connect", () => transport.ConnectLoop(port));
        return transport;
    }

    public bool TryDequeue(out TransportEvent transportEvent) => events.TryDequeue(out transportEvent);

    public void Send(int peer, byte[] packet)
    {
        if (packet == null || packet.Length == 0 || packet.Length > MessageCodec.MaxPacketSize)
        {
            throw new ArgumentException("Packet size out of range.", nameof(packet));
        }

        var connection = Find(peer);
        if (connection == null)
        {
            return;
        }

        var frame = new byte[packet.Length + 2];
        frame[0] = (byte)(packet.Length >> 8);
        frame[1] = (byte)packet.Length;
        Buffer.BlockCopy(packet, 0, frame, 2, packet.Length);
        try
        {
            lock (connection.WriteLock)
            {
                connection.Stream.Write(frame, 0, frame.Length);
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            Close(connection);
        }
    }

    public void Disconnect(int peer)
    {
        var connection = Find(peer);
        if (connection != null)
        {
            Close(connection);
        }
    }

    public void Dispose()
    {
        disposed = true;
        try
        {
            listener?.Stop();
        }
        catch (SocketException)
        {
            // Already closed.
        }

        List<Connection> open;
        lock (gate)
        {
            open = new List<Connection>(connections.Values);
        }

        foreach (var connection in open)
        {
            Close(connection);
        }
    }

    private static void StartThread(string name, ThreadStart body) =>
        new Thread(body) { IsBackground = true, Name = Plugin.Name + ".tcp." + name }.Start();

    private static bool IsConnectionError(Exception ex) =>
        ex is IOException || ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException;

    private void AcceptLoop()
    {
        while (!disposed)
        {
            TcpClient client;
            try
            {
                client = listener!.AcceptTcpClient();
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                if (disposed)
                {
                    return;
                }

                continue;
            }

            var connection = Register(client, peer: null);
            if (connection != null)
            {
                StartThread("read", () => ReadLoop(connection));
            }
        }
    }

    private void ConnectLoop(int port)
    {
        for (var attempt = 0; attempt < ConnectAttempts && !disposed; attempt++)
        {
            var client = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                client.Connect(IPAddress.Loopback, port);
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                client.Close();
                Thread.Sleep(ConnectRetryMs);
                continue;
            }

            var connection = Register(client, peer: 0);
            if (connection != null)
            {
                ReadLoop(connection);
            }

            return;
        }

        events.Enqueue(new TransportEvent(TransportEventKind.Disconnected, 0));
    }

    /// <summary>Takes a connected socket into the peer table; closes it instead if the transport is full or shut down.</summary>
    private Connection? Register(TcpClient client, int? peer)
    {
        Connection connection;
        lock (gate)
        {
            if (disposed || connections.Count >= MaxConnections)
            {
                client.Close();
                return null;
            }

            client.NoDelay = true;
            client.SendTimeout = SendTimeoutMs;
            connection = new Connection(peer ?? nextPeer++, client);
            connections.Add(connection.Peer, connection);
        }

        events.Enqueue(new TransportEvent(TransportEventKind.Connected, connection.Peer));
        return connection;
    }

    private void ReadLoop(Connection connection)
    {
        var header = new byte[2];
        try
        {
            while (!disposed && ReadExactly(connection.Stream, header, 2))
            {
                var length = (header[0] << 8) | header[1];
                if (length == 0 || length > MessageCodec.MaxPacketSize || events.Count >= MaxQueuedEvents)
                {
                    // Not a frame of ours, or a peer sending faster than the game can take it.
                    break;
                }

                var packet = new byte[length];
                if (!ReadExactly(connection.Stream, packet, length))
                {
                    break;
                }

                events.Enqueue(new TransportEvent(TransportEventKind.Packet, connection.Peer, packet));
            }
        }
        catch (Exception ex) when (IsConnectionError(ex))
        {
            // Connection gone; reported below.
        }

        Close(connection);
    }

    private static bool ReadExactly(NetworkStream stream, byte[] buffer, int count)
    {
        var done = 0;
        while (done < count)
        {
            var read = stream.Read(buffer, done, count - done);
            if (read <= 0)
            {
                return false;
            }

            done += read;
        }

        return true;
    }

    private Connection? Find(int peer)
    {
        lock (gate)
        {
            return connections.TryGetValue(peer, out var connection) ? connection : null;
        }
    }

    /// <summary>Closes a connection once, however many threads notice its end, and reports it.</summary>
    private void Close(Connection connection)
    {
        lock (gate)
        {
            if (!connections.Remove(connection.Peer))
            {
                return;
            }
        }

        connection.Client.Close();
        events.Enqueue(new TransportEvent(TransportEventKind.Disconnected, connection.Peer));
    }

    private sealed class Connection
    {
        public Connection(int peer, TcpClient client)
        {
            Peer = peer;
            Client = client;
            Stream = client.GetStream();
        }

        public int Peer { get; }

        public TcpClient Client { get; }

        public NetworkStream Stream { get; }

        public object WriteLock { get; } = new object();
    }
}
