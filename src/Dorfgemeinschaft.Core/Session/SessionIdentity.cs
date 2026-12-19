namespace Dorfgemeinschaft.Session;

/// <summary>What a participant states about itself in the handshake.</summary>
public sealed class SessionIdentity
{
    public SessionIdentity(string modVersion, string gameVersion, string playerName, string? playerKey = null)
    {
        ModVersion = modVersion;
        GameVersion = gameVersion;
        PlayerName = playerName;
        PlayerKey = playerKey != null && Groups.Group.IsPlayerKey(playerKey) ? playerKey : KeyForName(playerName);
    }

    /// <summary>Who this player is for groups: from the transport (Steam ID) where there is one, otherwise from the name.</summary>
    public string PlayerKey { get; }

    /// <summary>The key of a player known only by name (development games).</summary>
    public static string KeyForName(string? name)
    {
        var clean = Session.PlayerName.Sanitize(name);
        var key = new System.Text.StringBuilder("name:");
        foreach (var c in clean)
        {
            key.Append(c > ' ' && c <= '~' ? c : '_');
        }

        return key.Length > Groups.Group.MaxKeyLength ? key.ToString(0, Groups.Group.MaxKeyLength) : key.ToString();
    }

    public string ModVersion { get; }

    public string GameVersion { get; }

    public string PlayerName { get; }
}
