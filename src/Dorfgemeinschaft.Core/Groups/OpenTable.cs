using System;
using System.Globalization;
using Dorfgemeinschaft.Updates;

namespace Dorfgemeinschaft.Groups;

/// <summary>
/// A friend's table that is open for a group: what the host writes into the lobby's data, and what
/// a member's game reads from it to show "Open at Mara" on its own card of the group. Lobby
/// data comes from other players' games and is checked like any network message.
/// </summary>
public static class OpenTable
{
    /// <summary>Lobby data key: the group the table plays with, as 32 hex digits.</summary>
    public const string GroupKey = "group";

    /// <summary>Lobby data key: how many players sit at the table.</summary>
    public const string PlayersKey = "players";

    /// <summary>Lobby data key: the host's Steam ID; a table is only shown at the friend who hosts it.</summary>
    public const string HostKey = "host";

    public static string GroupValue(Guid group) => group.ToString("N", CultureInfo.InvariantCulture);

    public static string PlayersValue(int players) => players.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a lobby's data: a table of this mod, for a group, with 1 to <paramref name="maxPlayers"/> players.
    /// False for anything else. The table may be of another version (nobody can sit down there, but the player is
    /// told why), so <paramref name="version"/> must be a well-formed one.
    /// </summary>
    public static bool TryRead(string? version, string? group, string? players, int maxPlayers, out Guid groupId, out int playerCount)
    {
        groupId = Guid.Empty;
        playerCount = 0;
        return SemanticVersion.TryParse(version, out _)
            && group != null && group.Length == 32 && Guid.TryParseExact(group, "N", out groupId) && groupId != Guid.Empty
            && players != null && players.Length is > 0 and <= 2
            && int.TryParse(players, NumberStyles.None, CultureInfo.InvariantCulture, out playerCount)
            && playerCount >= 1 && playerCount <= maxPlayers;
    }

    /// <summary>
    /// Who may sit down at a Steam table: the members of its group and the host's friends (whom the
    /// host invites through Steam). Everyone else is turned away, even if a guest invited them, and
    /// so is a player a host removed from the group, friend or not.
    /// </summary>
    public static Admission Admits(string key, Group? group, Func<string, bool> isHostsFriend)
    {
        if (isHostsFriend == null)
        {
            throw new ArgumentNullException(nameof(isHostsFriend));
        }

        if (group != null && group.IsRemoved(key))
        {
            return Admission.Removed;
        }

        return (group != null && group.IsMember(key)) || isHostsFriend(key) ? Admission.Admitted : Admission.NotInvited;
    }
}

/// <summary>Whether a player may sit down at a table, and if not, why.</summary>
public enum Admission
{
    Admitted,

    /// <summary>Neither a member of the group nor a friend of the host.</summary>
    NotInvited,

    /// <summary>A host removed this player from the group.</summary>
    Removed,
}
