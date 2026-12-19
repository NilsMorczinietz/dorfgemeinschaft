namespace Dorfgemeinschaft.Groups;

/// <summary>
/// When what a group game unlocks (a reward of a challenge level reached during the game) takes
/// effect. Fixed per game when it begins and kept with its open game: a continued game is placed
/// again under the rule it was played with, or its tiles would no longer match.
/// </summary>
public enum UnlockTiming : byte
{
    /// <summary>
    /// At once, in the same game, as in a game of one's own. Every player's game unlocks at the
    /// same placement: challenges advance with the same placements in the same order everywhere.
    /// </summary>
    AtOnce = 0,

    /// <summary>
    /// From the group's next game on. Games begun before 0.3.0 (group files before version 4) were
    /// played this way and finish this way.
    /// </summary>
    NextGame = 1,
}

/// <summary>Checks for <see cref="UnlockTiming"/> values that come from files or the network.</summary>
public static class UnlockTimings
{
    public static bool IsDefined(UnlockTiming timing) => timing == UnlockTiming.AtOnce || timing == UnlockTiming.NextGame;

    /// <summary>The rule of a game both copies know: games begun under the old rule keep it (see <see cref="UnlockTiming.NextGame"/>).</summary>
    public static UnlockTiming Merge(UnlockTiming mine, UnlockTiming theirs) =>
        mine == UnlockTiming.NextGame || theirs == UnlockTiming.NextGame ? UnlockTiming.NextGame : UnlockTiming.AtOnce;
}
