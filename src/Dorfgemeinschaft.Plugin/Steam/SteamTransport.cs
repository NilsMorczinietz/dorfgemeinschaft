using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Dorfgemeinschaft.Net;
using Steamworks;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// Carries the session's packets between the members of one Steam lobby with
/// ISteamNetworkingMessages (reliable, ordered, relayed by Steam; the players' IP addresses are
/// not exchanged). The lobby is the guest list: the host talks only to lobby members, a client
/// only to the lobby owner. Everything from anyone else is ignored.
/// Main thread only; Steam is polled from <see cref="TryDequeue"/>.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "Disposed through INetTransport.Dispose.")]
internal sealed class SteamTransport : INetTransport
{
    /// <summary>Messages of the mod travel on their own channel number.</summary>
    public const int Channel = 4711;

    private const int HostPeer = 0;
    private const int MaxMessagesPerPoll = 32;

    private readonly Queue<TransportEvent> events = new Queue<TransportEvent>();
    private readonly IntPtr[] received = new IntPtr[MaxMessagesPerPoll];
    private readonly HashSet<ulong> waitingForMembership = new HashSet<ulong>();
    private readonly PeerTable peers = new PeerTable(MessageCodec.MaxPlayers);
    private readonly IntPtr matchmaking;
    private readonly IntPtr messages;
    private readonly ulong lobbyId;
    private readonly ulong hostId;
    private readonly bool isHost;
    private readonly Callback<NetworkingSessionRequest> sessionRequested;
    private readonly Callback<NetworkingSessionFailed> sessionFailed;
    private readonly Callback<LobbyChatUpdate> lobbyChanged;
    private IntPtr identity;
    private bool hostLost;

    private SteamTransport(ulong lobbyId, ulong hostId, bool isHost)
    {
        this.lobbyId = lobbyId;
        this.hostId = hostId;
        this.isHost = isHost;
        matchmaking = SteamNative.Matchmaking();
        messages = SteamNative.NetworkingMessages();
        identity = Marshal.AllocHGlobal(SteamNative.IdentitySize);
        sessionRequested = Callback<NetworkingSessionRequest>.Create(OnSessionRequested);
        sessionFailed = Callback<NetworkingSessionFailed>.Create(OnSessionFailed);
        lobbyChanged = Callback<LobbyChatUpdate>.Create(OnLobbyChanged);
    }

    /// <summary>True when the networking interface of the running Steam client is available.</summary>
    public static bool IsAvailable => SteamNative.NetworkingMessages() != IntPtr.Zero && SteamNative.Matchmaking() != IntPtr.Zero;

    /// <summary>For the owner of <paramref name="lobbyId"/>: lobby members may connect.</summary>
    public static SteamTransport Host(ulong lobbyId, ulong selfId) => new SteamTransport(lobbyId, selfId, isHost: true);

    /// <summary>For a member of <paramref name="lobbyId"/>: talks to the lobby owner only.</summary>
    public static SteamTransport Client(ulong lobbyId, ulong hostId)
    {
        var transport = new SteamTransport(lobbyId, hostId, isHost: false);

        // Being in the lobby is the connection; the session's first packet opens the message channel.
        transport.events.Enqueue(new TransportEvent(TransportEventKind.Connected, HostPeer));
        return transport;
    }

    public bool TryDequeue(out TransportEvent transportEvent)
    {
        if (events.Count == 0 && identity != IntPtr.Zero)
        {
            Poll();
        }

        if (events.Count == 0)
        {
            transportEvent = default;
            return false;
        }

        transportEvent = events.Dequeue();
        return true;
    }

    public void Send(int peer, byte[] packet)
    {
        if (packet == null || packet.Length == 0 || packet.Length > MessageCodec.MaxPacketSize)
        {
            throw new ArgumentException("Packet size out of range.", nameof(packet));
        }

        if (identity == IntPtr.Zero || !TryGetSteamId(peer, out var steamId))
        {
            return;
        }

        var result = SteamNative.SendMessageToUser(messages, Identity(steamId), packet, (uint)packet.Length, SteamNative.SendReliable, Channel);
        if (result != SteamNative.ResultOk)
        {
            Plugin.Log.LogWarning($"Steam: sending to peer {peer} failed (EResult {result}).");
            Disconnect(peer);
        }
    }

    public void Disconnect(int peer)
    {
        if (identity == IntPtr.Zero || !TryGetSteamId(peer, out var steamId))
        {
            return;
        }

        SteamNative.CloseSessionWithUser(messages, Identity(steamId));
        Forget(peer);
    }

    /// <summary>Closes all message sessions and leaves the lobby.</summary>
    public void Dispose()
    {
        if (identity == IntPtr.Zero)
        {
            return;
        }

        sessionRequested.Dispose();
        sessionFailed.Dispose();
        lobbyChanged.Dispose();

        // Once the game has shut Steam down (when the window closes), a call into it would crash the game; Steam has
        // closed the sessions and the lobby itself then.
        if (!SteamManager.Initialized)
        {
            Plugin.Log.LogInfo("Steam: already shut down; the lobby closed with it.");
        }
        else
        {
            if (isHost)
            {
                foreach (var steamId in new List<ulong>(peers.Ids))
                {
                    SteamNative.CloseSessionWithUser(messages, Identity(steamId));
                }
            }
            else
            {
                SteamNative.CloseSessionWithUser(messages, Identity(hostId));
            }

            SteamNative.LeaveLobby(matchmaking, lobbyId);
        }

        Marshal.FreeHGlobal(identity);
        identity = IntPtr.Zero;
    }

    private void Poll()
    {
        var count = SteamNative.ReceiveMessagesOnChannel(messages, Channel, received, MaxMessagesPerPoll);
        for (var i = 0; i < count; i++)
        {
            var message = received[i];
            received[i] = IntPtr.Zero;
            try
            {
                Accept(message);
            }
            finally
            {
                SteamNative.ReleaseMessage(message);
            }
        }
    }

    /// <summary>Copies one received message into the event queue if its sender is someone we talk to.</summary>
    private void Accept(IntPtr message)
    {
        var size = Marshal.ReadInt32(message, SteamNative.MessageSizeOffset);
        var data = Marshal.ReadIntPtr(message, SteamNative.MessageDataOffset);
        var senderType = Marshal.ReadInt32(message, SteamNative.MessageIdentityOffset + SteamNative.IdentityTypeOffset);
        var sender = unchecked((ulong)Marshal.ReadInt64(message, SteamNative.MessageIdentityOffset + SteamNative.IdentitySteamIdOffset));
        if (senderType != SteamNative.IdentityTypeSteamId || sender == 0)
        {
            return;
        }

        int peer;
        if (!isHost)
        {
            if (sender != hostId || hostLost)
            {
                return;
            }

            peer = HostPeer;
        }
        else if (!peers.TryGetPeer(sender, out peer))
        {
            if (!IsLobbyMember(sender) || !peers.TryAdd(sender, out peer))
            {
                return;
            }

            events.Enqueue(new TransportEvent(TransportEventKind.Connected, peer));
        }

        if (size <= 0 || size > MessageCodec.MaxPacketSize || data == IntPtr.Zero)
        {
            // Not a packet of ours. An empty packet makes the session drop this peer.
            events.Enqueue(new TransportEvent(TransportEventKind.Packet, peer, Array.Empty<byte>()));
            return;
        }

        var packet = new byte[size];
        Marshal.Copy(data, packet, 0, size);
        events.Enqueue(new TransportEvent(TransportEventKind.Packet, peer, packet));
    }

    private void OnSessionRequested(NetworkingSessionRequest request)
    {
        if (request.IdentityType != SteamNative.IdentityTypeSteamId || identity == IntPtr.Zero)
        {
            return;
        }

        var allowed = isHost ? IsLobbyMember(request.SteamId) : request.SteamId == hostId && !hostLost;
        if (allowed)
        {
            SteamNative.AcceptSessionWithUser(messages, Identity(request.SteamId));
        }
        else if (isHost && waitingForMembership.Count < 16)
        {
            // The request can overtake the news that this user joined the lobby; decided when that arrives.
            // Requests that are never accepted simply expire.
            waitingForMembership.Add(request.SteamId);
        }
    }

    private void OnSessionFailed(NetworkingSessionFailed failure)
    {
        if (failure.IdentityType == SteamNative.IdentityTypeSteamId)
        {
            Lost(failure.SteamId);
        }
    }

    private void OnLobbyChanged(LobbyChatUpdate update)
    {
        if (update.LobbyId != lobbyId || identity == IntPtr.Zero)
        {
            return;
        }

        if (update.StateChange != LobbyChatUpdate.Entered)
        {
            waitingForMembership.Remove(update.UserChanged);
            Lost(update.UserChanged);
        }
        else if (isHost && waitingForMembership.Remove(update.UserChanged))
        {
            SteamNative.AcceptSessionWithUser(messages, Identity(update.UserChanged));
        }
    }

    /// <summary>A participant is gone: left the lobby or the message session broke down.</summary>
    private void Lost(ulong steamId)
    {
        if (isHost)
        {
            if (peers.TryGetPeer(steamId, out var peer))
            {
                SteamNative.CloseSessionWithUser(messages, Identity(steamId));
                Forget(peer);
            }
        }
        else if (steamId == hostId)
        {
            Forget(HostPeer);
        }
    }

    private void Forget(int peer)
    {
        if (isHost ? peers.Remove(peer) : !hostLost)
        {
            hostLost |= !isHost;
            events.Enqueue(new TransportEvent(TransportEventKind.Disconnected, peer));
        }
    }

    /// <summary>A player's key in groups: their Steam ID, the same on every computer and in every name.</summary>
    public static string KeyFor(ulong steamId) => "steam:" + steamId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Guest: the group key of the host (the lobby owner at joining); null for the host's own transport.</summary>
    public string? HostKey => isHost ? null : KeyFor(hostId);

    /// <summary>The group key of a peer; null for a peer this transport does not know.</summary>
    public string? KeyOf(int peer) => TryGetSteamId(peer, out var steamId) ? KeyFor(steamId) : null;

    private bool TryGetSteamId(int peer, out ulong steamId)
    {
        if (isHost)
        {
            return peers.TryGetId(peer, out steamId);
        }

        steamId = hostId;
        return peer == HostPeer && !hostLost;
    }

    private bool IsLobbyMember(ulong steamId)
    {
        var count = Math.Min(SteamNative.GetNumLobbyMembers(matchmaking, lobbyId), 64);
        for (var i = 0; i < count; i++)
        {
            if (SteamNative.GetLobbyMemberByIndex(matchmaking, lobbyId, i) == steamId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The one reusable native identity buffer, set to <paramref name="steamId"/>.</summary>
    private IntPtr Identity(ulong steamId)
    {
        SteamNative.IdentityClear(identity);
        SteamNative.IdentitySetSteamId(identity, steamId);
        return identity;
    }
}
