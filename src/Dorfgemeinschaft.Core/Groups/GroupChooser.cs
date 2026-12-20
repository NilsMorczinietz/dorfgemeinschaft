using System;
using System.Collections.Generic;
using System.Linq;

namespace Dorfgemeinschaft.Groups;

/// <summary>Which of the host's groups fits the players in the lobby.</summary>
public static class GroupChooser
{
    /// <summary>
    /// The host's groups in the order the host steps through them: the most players present first,
    /// then the most recently played.
    /// </summary>
    public static IReadOnlyList<Group> Rank(IEnumerable<Group> groups, IReadOnlyCollection<string> present)
    {
        if (groups == null)
        {
            throw new ArgumentNullException(nameof(groups));
        }

        var keys = new HashSet<string>(present ?? throw new ArgumentNullException(nameof(present)), StringComparer.Ordinal);
        return groups
            .OrderByDescending(g => g.ActiveMembers.Count(m => keys.Contains(m.Key)))
            .ThenByDescending(g => g.LastPlayed)
            .ThenBy(g => g.Id)
            .ToList();
    }

    /// <summary>
    /// The group to suggest: with others in the lobby, the best group that at least one of them
    /// belongs to (null, a new group, when none does); alone, the most recently played group.
    /// </summary>
    public static Group? Suggest(IEnumerable<Group> groups, IReadOnlyCollection<string> present, string hostKey)
    {
        var others = new HashSet<string>(present ?? throw new ArgumentNullException(nameof(present)), StringComparer.Ordinal);
        others.Remove(hostKey);
        var ranked = Rank(groups, present);
        if (others.Count == 0)
        {
            return ranked.OrderByDescending(g => g.LastPlayed).ThenBy(g => g.Id).FirstOrDefault();
        }

        return ranked.FirstOrDefault(g => g.ActiveMembers.Any(m => others.Contains(m.Key)));
    }
}
