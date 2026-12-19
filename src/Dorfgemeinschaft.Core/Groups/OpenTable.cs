using System;
using System.Globalization;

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
    /// Reads a lobby's data: a table of this mod in this version, for a group, with 1 to
    /// <paramref name="maxPlayers"/> players. False for anything else.
    /// </summary>
    public static bool TryRead(string? version, string expectedVersion, string? group, string? players, int maxPlayers, out Guid groupId, out int playerCount)
    {
        groupId = Guid.Empty;
        playerCount = 0;
        return version == expectedVersion
            && group != null && group.Length == 32 && Guid.TryParseExact(group, "N", out groupId) && groupId != Guid.Empty
            && players != null && players.Length is > 0 and <= 2
            && int.TryParse(players, NumberStyles.None, CultureInfo.InvariantCulture, out playerCount)
            && playerCount >= 1 && playerCount <= maxPlayers;
    }

    /// <summary>
    /// Who may sit down at a Steam table: the members of its group and the host's friends (whom the
    /// host invites through Steam). Everyone else is turned away, even if a guest invited them.
    /// </summary>
    public static bool Admits(string key, Group? group, Func<string, bool> isHostsFriend) =>
        (group != null && group.IsMember(key)) || (isHostsFriend ?? throw new ArgumentNullException(nameof(isHostsFriend)))(key);
}
