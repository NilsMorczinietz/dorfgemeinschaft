namespace Dorfgemeinschaft.Localization;

/// <summary>Where the host of a save game is, as far as Steam tells this player.</summary>
public enum HostWhereabouts
{
    /// <summary>Not known, e.g. a save game without a Steam host.</summary>
    Unknown,

    /// <summary>Not a Steam friend: Steam does not say whether they play.</summary>
    NotAFriend,
    Offline,

    /// <summary>Online, but not in Dorfromantik.</summary>
    NotPlaying,

    /// <summary>In Dorfromantik, without this save game open.</summary>
    Playing,

    /// <summary>The save game is open: the player can sit down.</summary>
    TableOpen,
}

/// <summary>What a player reads who clicks a save game of another host: why it is not open, and what happens next.</summary>
public static class HostAway
{
    public static string Title(UiLanguage language, HostWhereabouts where) =>
        UiStrings.Get(language, where == HostWhereabouts.TableOpen ? UiText.HostOpenTitle : UiText.HostAwayTitle);

    /// <param name="host">The host's name; empty if not known.</param>
    public static string Describe(UiLanguage language, HostWhereabouts where, string host)
    {
        var what = where switch
        {
            HostWhereabouts.NotAFriend => UiText.HostAwayNotAFriend,
            HostWhereabouts.Offline => UiText.HostAwayOffline,
            HostWhereabouts.NotPlaying => UiText.HostAwayNotPlaying,
            HostWhereabouts.Playing => UiText.HostAwayPlaying,
            HostWhereabouts.TableOpen => UiText.HostOpen,
            _ => UiText.HostAwayUnknown,
        };
        var text = UiStrings.FormatHost(language, what, host);

        // To someone who is not a friend the save game never shows as open; the text says what helps instead.
        return where is HostWhereabouts.TableOpen or HostWhereabouts.NotAFriend ? text : text + " " + UiStrings.Get(language, UiText.HostAwayNext);
    }
}
