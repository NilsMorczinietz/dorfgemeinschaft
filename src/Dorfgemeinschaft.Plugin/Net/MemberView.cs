using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>Where a player of a save game is, as the players page shows it.</summary>
internal enum MemberState
{
    AtTable,
    Away,
}

/// <summary>One player of the table's save game, as the screen lists them.</summary>
internal sealed class MemberView
{
    public MemberView(string key, string name, MemberState state, bool isLocal, bool isHost, bool isNew)
    {
        Key = key;
        Name = name;
        State = state;
        IsLocal = isLocal;
        IsHost = isHost;
        IsNew = isNew;
    }

    /// <summary>The player key ("" when a guest cannot tell it).</summary>
    public string Key { get; }

    public string Name { get; }

    public MemberState State { get; }

    /// <summary>This computer's player.</summary>
    public bool IsLocal { get; }

    /// <summary>The player who hosts the table.</summary>
    public bool IsHost { get; }

    /// <summary>Sits at the table and becomes a player of the save game with this game.</summary>
    public bool IsNew { get; }

    /// <summary>
    /// The players of a save game as the screen lists them: who sits at the table (in seat order, newcomers
    /// included), then who is away, then who was removed (each by name).
    /// </summary>
    /// <param name="keyOfSeat">The key of a seat's player, where it is known (the host knows every one); null else.</param>
    public static IReadOnlyList<MemberView> List(Group? group, IEnumerable<PlayerSeat> seats, int localPlayer, Func<int, string?> keyOfSeat, string ownKey)
    {
        var list = new List<MemberView>();
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var seat in seats.Where(s => s.Present))
        {
            // A guest knows the others only by name.
            var key = keyOfSeat(seat.Index) ?? group?.Members.FirstOrDefault(m => m.Name == seat.Name && !m.Removed)?.Key ?? string.Empty;
            var known = key.Length > 0 && group != null && group.IsMember(key);
            list.Add(new MemberView(key, seat.Name, MemberState.AtTable, seat.Index == localPlayer, seat.Index == 0, isNew: group is { Members.Count: > 0 } && !known));
            if (key.Length > 0)
            {
                listed.Add(key);
            }
        }

        if (group != null)
        {
            // Removed players are not listed: they no longer belong (the file keeps them, so that copies agree).
            foreach (var member in group.Members.Where(m => !m.Removed && !listed.Contains(m.Key))
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                list.Add(new MemberView(member.Key, member.Name, MemberState.Away, member.Key == ownKey, isHost: false, isNew: false));
            }
        }

        return list;
    }
}
