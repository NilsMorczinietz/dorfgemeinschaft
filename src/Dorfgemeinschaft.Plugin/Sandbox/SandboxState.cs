using System.Collections.Generic;

namespace Dorfgemeinschaft.Plugin.Sandbox;

/// <summary>
/// State of the sandbox: an isolated game profile for automated runs (and later for multiplayer
/// sessions). While active, the game reads and writes its save files in <see cref="ProfilePath"/>,
/// changes to player preferences stay in memory, and nothing is written to Steam.
/// </summary>
internal static class SandboxState
{
    /// <summary>Marker for a preference that was deleted inside the sandbox.</summary>
    private static readonly object Deleted = new object();

    private static readonly Dictionary<string, object> Preferences = new Dictionary<string, object>();
    private static bool allDeleted;

    public static bool IsActive { get; private set; }

    public static string ProfilePath { get; private set; } = string.Empty;

    /// <summary>Writes to Steam (achievements, stats, leaderboards) that were stopped so far; for checks.</summary>
    public static int BlockedSteamWrites { get; private set; }

    /// <summary>
    /// Challenges and rewards stay as they are (multiplayer outside a group game): every player's
    /// game must be built from the same content, so nobody's progress may change it.
    /// </summary>
    public static bool ProgressFrozen { get; private set; }

    /// <summary>
    /// During a group game: challenges advance as in a game of one's own, but rewards they unlock
    /// count only from the next game on (<see cref="DeferredRewards"/>). A reward unlocked during
    /// the game would change at once which tiles can come up, and the players' games would part.
    /// </summary>
    public static bool RewardsDeferred { get; private set; }

    /// <summary>Rewards unlocked during the current group game, with their new state; they go into the group's progress.</summary>
    public static Dictionary<string, int> DeferredRewards { get; } = new Dictionary<string, int>(System.StringComparer.Ordinal);

    /// <summary>Challenge checks and reward changes skipped while progress is frozen; for checks.</summary>
    public static int SkippedProgressChanges { get; private set; }

    /// <summary>Preference writes that bypassed the game's accessor and were kept in memory.</summary>
    public static int DirectPreferenceWrites { get; private set; }

    public static void CountBlockedSteamWrite() => BlockedSteamWrites++;

    public static void CountDirectPreferenceWrite() => DirectPreferenceWrites++;

    public static void CountSkippedProgressChange() => SkippedProgressChanges++;

    public static void FreezeProgress()
    {
        ProgressFrozen = true;
        RewardsDeferred = false;
    }

    /// <summary>A group game begins: its challenges count, its unlocks wait for the next game.</summary>
    public static void BeginGroupGame()
    {
        ProgressFrozen = false;
        RewardsDeferred = true;
        DeferredRewards.Clear();
    }

    public static void Activate(string profilePath)
    {
        ProfilePath = profilePath;
        IsActive = true;
    }

    public static void SetPreference(string key, object value) => Preferences[key] = value;

    public static void DeletePreference(string key) => Preferences[key] = Deleted;

    public static void DeleteAllPreferences()
    {
        Preferences.Clear();
        allDeleted = true;
    }

    /// <summary>
    /// Looks a preference up in the sandbox. Returns false when the real preference store should
    /// answer (key untouched in the sandbox); otherwise <paramref name="value"/> is the sandbox
    /// value, or null when the key counts as absent.
    /// </summary>
    public static bool TryGetPreference(string key, out object? value)
    {
        if (Preferences.TryGetValue(key, out var stored))
        {
            value = ReferenceEquals(stored, Deleted) ? null : stored;
            return true;
        }

        value = null;
        return allDeleted;
    }
}
