using System.Collections.Generic;

namespace Dorfgemeinschaft.Net;

/// <summary>
/// Gives each remote participant of a host (identified by a 64-bit id such as a Steam id) the
/// small connection number the session logic works with. Numbers start at 1 and are never reused,
/// so a late packet can not be mistaken for one of a newer participant.
/// </summary>
public sealed class PeerTable
{
    private readonly Dictionary<ulong, int> peerById = new Dictionary<ulong, int>();
    private readonly Dictionary<int, ulong> idByPeer = new Dictionary<int, ulong>();
    private readonly int capacity;
    private int nextPeer = 1;

    public PeerTable(int capacity) => this.capacity = capacity;

    public int Count => peerById.Count;

    public IEnumerable<ulong> Ids => peerById.Keys;

    public bool TryGetPeer(ulong id, out int peer) => peerById.TryGetValue(id, out peer);

    public bool TryGetId(int peer, out ulong id) => idByPeer.TryGetValue(peer, out id);

    /// <summary>Registers a participant. False if it is already known or the table is full.</summary>
    public bool TryAdd(ulong id, out int peer)
    {
        peer = 0;
        if (id == 0 || peerById.ContainsKey(id) || peerById.Count >= capacity)
        {
            return false;
        }

        peer = nextPeer++;
        peerById.Add(id, peer);
        idByPeer.Add(peer, id);
        return true;
    }

    public bool Remove(int peer)
    {
        if (!idByPeer.TryGetValue(peer, out var id))
        {
            return false;
        }

        idByPeer.Remove(peer);
        peerById.Remove(id);
        return true;
    }
}
