using System;
using System.Collections.Generic;
using System.Linq;

namespace Dorfgemeinschaft.Session;

/// <summary>
/// Host: who is on the way to the table. A guest is in the Steam lobby a moment before the session gives them a seat;
/// meanwhile their name can already be shown. Someone who had a seat and lost it (left, removed) is leaving, not joining.
/// </summary>
public sealed class JoiningPlayers
{
    /// <summary>After this long without a seat they are not shown any more: the session gives up on them too.</summary>
    public const long PatienceMs = HostSession.HelloTimeoutMs;

    private readonly Dictionary<ulong, long> since = new Dictionary<ulong, long>();
    private readonly HashSet<ulong> seated = new HashSet<ulong>();

    /// <summary>The members on their way, in the order they came.</summary>
    /// <param name="members">Everyone in the lobby except the host.</param>
    /// <param name="hasSeat">Whether a member sits at the table.</param>
    public IReadOnlyList<ulong> Update(IReadOnlyCollection<ulong> members, Func<ulong, bool> hasSeat, long nowMs)
    {
        if (members == null)
        {
            throw new ArgumentNullException(nameof(members));
        }

        if (hasSeat == null)
        {
            throw new ArgumentNullException(nameof(hasSeat));
        }

        foreach (var gone in since.Keys.Concat(seated).Where(id => !members.Contains(id)).Distinct().ToList())
        {
            since.Remove(gone);
            seated.Remove(gone);
        }

        foreach (var member in members)
        {
            if (hasSeat(member))
            {
                seated.Add(member);
                since.Remove(member);
            }
            else if (!seated.Contains(member) && !since.ContainsKey(member))
            {
                since[member] = nowMs;
            }
        }

        return since.Where(entry => nowMs - entry.Value < PatienceMs).OrderBy(entry => entry.Value).Select(entry => entry.Key).ToList();
    }

    public void Clear()
    {
        since.Clear();
        seated.Clear();
    }
}
