using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Groups;

/// <summary>How a game of the group's history ended.</summary>
public enum GameEnding
{
    /// <summary>Played until the landscape was complete.</summary>
    Finished = 0,

    /// <summary>Left unfinished: the players started a new game instead.</summary>
    Abandoned = 1,
}

/// <summary>
/// One game in a group's history: when, how it was played (its settings), how far it got and what
/// each player added. No board: the history is for remembering, not for replaying. Immutable.
/// </summary>
public sealed class GameRecord
{
    public GameRecord(Guid id, long started, long ended, GameSettings settings, GameEnding ending, int score, int tiles, int unlocked, IReadOnlyList<PlayerTally>? players, int heartPoints = 0)
    {
        var list = players?.ToArray() ?? Array.Empty<PlayerTally>();
        if (id == Guid.Empty || started < 0 || ended < 0 || score < 0 || tiles < 0 || tiles > OpenGame.MaxMoves
            || unlocked < 0 || unlocked > GroupProgress.MaxRewards || (ending != GameEnding.Finished && ending != GameEnding.Abandoned)
            || heartPoints < 0 || heartPoints > HeartValue.MaxTotal
            || list.Length > GameTally.MaxEntries
            || list.Any(p => p.Name == null || p.Name.Length == 0 || PlayerName.Clean(p.Name) != p.Name || p.Tiles > OpenGame.MaxMoves)
            || list.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != list.Length)
        {
            throw new ArgumentException("Invalid game record.");
        }

        Id = id;
        Started = started;
        Ended = ended;
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        Ending = ending;
        Score = score;
        Tiles = tiles;
        Unlocked = unlocked;
        Players = list;
        HeartPoints = heartPoints;
    }

    /// <summary>The game's id, as in <see cref="OpenGame.Id"/>: each game has one record.</summary>
    public Guid Id { get; }

    /// <summary>When the game began, in milliseconds since 1970 (UTC).</summary>
    public long Started { get; }

    /// <summary>When it was finished or last played before it was abandoned.</summary>
    public long Ended { get; }

    public GameSettings Settings { get; }

    public GameEnding Ending { get; }

    /// <summary>The game's own score, without the hearts.</summary>
    public int Score { get; }

    /// <summary>What the hearts on the board brought at the end; 0 for a game that was not finished.</summary>
    public int HeartPoints { get; }

    /// <summary>The game's result: its score and the hearts.</summary>
    public int Total => (int)Math.Min(int.MaxValue, (long)Score + HeartPoints);

    /// <summary>The same record with these points for its hearts.</summary>
    internal GameRecord WithHeartPoints(int heartPoints) =>
        heartPoints == HeartPoints ? this : new GameRecord(Id, Started, Ended, Settings, Ending, Score, Tiles, Unlocked, Players, heartPoints);

    /// <summary>Tiles placed in the game.</summary>
    public int Tiles { get; }

    /// <summary>Rewards the group unlocked in this game.</summary>
    public int Unlocked { get; }

    /// <summary>Tiles and points per player, in the order they first placed a tile; players not known are missing.</summary>
    public IReadOnlyList<PlayerTally> Players { get; }

    /// <summary>
    /// The record a group keeps when two copies know the same game differently: the finished one,
    /// else the longer, else the later, else (for copies that differ only in who is known) the one
    /// with more players and finally the first in a fixed order, so every merge settles on the same.
    /// </summary>
    public static GameRecord Better(GameRecord first, GameRecord second)
    {
        if (first == null)
        {
            throw new ArgumentNullException(nameof(first));
        }

        if (second == null)
        {
            throw new ArgumentNullException(nameof(second));
        }

        var order = Compare(first, second);
        return order >= 0 ? first : second;
    }

    /// <summary>True when both records say the same in every detail.</summary>
    public bool SameAs(GameRecord other) => other != null && Compare(this, other) == 0;

    private static int Compare(GameRecord a, GameRecord b)
    {
        int c;
        if ((c = (b.Ending == GameEnding.Finished ? 1 : 0).CompareTo(a.Ending == GameEnding.Finished ? 1 : 0)) != 0)
        {
            return -c;
        }

        if ((c = a.Tiles.CompareTo(b.Tiles)) != 0 || (c = a.Ended.CompareTo(b.Ended)) != 0 || (c = a.Players.Count.CompareTo(b.Players.Count)) != 0
            || (c = a.Score.CompareTo(b.Score)) != 0 || (c = a.HeartPoints.CompareTo(b.HeartPoints)) != 0 || (c = a.Unlocked.CompareTo(b.Unlocked)) != 0 || (c = b.Started.CompareTo(a.Started)) != 0)
        {
            return c;
        }

        // Equal so far: the settings and the players decide, by a fixed order of their values.
        var settingsA = a.Settings.Entries;
        var settingsB = b.Settings.Entries;
        if ((c = settingsB.Count.CompareTo(settingsA.Count)) != 0)
        {
            return c;
        }

        for (var i = 0; i < settingsA.Count; i++)
        {
            if ((c = settingsB[i].Key.CompareTo(settingsA[i].Key)) != 0 || (c = settingsB[i].Value.CompareTo(settingsA[i].Value)) != 0)
            {
                return c;
            }
        }

        for (var i = 0; i < a.Players.Count; i++)
        {
            if ((c = string.CompareOrdinal(b.Players[i].Name, a.Players[i].Name)) != 0
                || (c = a.Players[i].Tiles.CompareTo(b.Players[i].Tiles)) != 0
                || (c = a.Players[i].Points.CompareTo(b.Players[i].Points)) != 0)
            {
                return c;
            }
        }

        return 0;
    }
}

/// <summary>A group's history: its games, the most recent last, at most <see cref="MaxGames"/>.</summary>
public static class GameHistory
{
    /// <summary>Games kept per group; older ones drop out (the group still counts them in its statistics).</summary>
    public const int MaxGames = 50;

    /// <summary>Both histories in one: each game once (<see cref="GameRecord.Better"/>), ordered by end, the newest <see cref="MaxGames"/>.</summary>
    public static IReadOnlyList<GameRecord> Merge(IEnumerable<GameRecord> first, IEnumerable<GameRecord> second)
    {
        var byId = new Dictionary<Guid, GameRecord>();
        foreach (var record in (first ?? throw new ArgumentNullException(nameof(first))).Concat(second ?? throw new ArgumentNullException(nameof(second))))
        {
            byId[record.Id] = byId.TryGetValue(record.Id, out var known) ? GameRecord.Better(known, record) : record;
        }

        return Order(byId.Values);
    }

    /// <summary>The history with one more game (or a better record of a known one).</summary>
    public static IReadOnlyList<GameRecord> Add(IEnumerable<GameRecord> history, GameRecord record) =>
        Merge(history, new[] { record ?? throw new ArgumentNullException(nameof(record)) });

    /// <summary>True when <paramref name="known"/> has every game of <paramref name="other"/> at least as well.</summary>
    public static bool Covers(IReadOnlyList<GameRecord> known, IReadOnlyList<GameRecord> other)
    {
        var merged = Merge(known, other);
        return merged.Count == known.Count && merged.Zip(known, (m, k) => m.SameAs(k)).All(same => same);
    }

    /// <summary>Checksum over everything in the history, in order: equal on every copy that knows the same games the same way.</summary>
    public static int Hash(IReadOnlyList<GameRecord> history)
    {
        var hash = new StateHash();
        foreach (var record in history ?? throw new ArgumentNullException(nameof(history)))
        {
            foreach (var b in record.Id.ToByteArray())
            {
                hash.Add(b);
            }

            hash.Add(unchecked((int)record.Started)).Add((int)(record.Started >> 32));
            hash.Add(unchecked((int)record.Ended)).Add((int)(record.Ended >> 32));
            foreach (var entry in record.Settings.Entries)
            {
                hash.Add(entry.Key);
                hash.Add(entry.Value);
            }

            hash.Add((int)record.Ending);
            hash.Add(record.Score);
            hash.Add(record.HeartPoints);
            hash.Add(record.Tiles);
            hash.Add(record.Unlocked);
            foreach (var player in record.Players)
            {
                hash.Add(player.Name);
                hash.Add(player.Tiles);
                hash.Add(player.Points);
            }
        }

        return hash.Value;
    }

    /// <summary>
    /// One page of the history to show, the newest game first: page 0 holds the newest
    /// <paramref name="perPage"/> games. A page beyond the last is the last one.
    /// </summary>
    public static IReadOnlyList<GameRecord> Page(IReadOnlyList<GameRecord> history, int page, int perPage)
    {
        if (history == null)
        {
            throw new ArgumentNullException(nameof(history));
        }

        var size = perPage >= 1 ? perPage : throw new ArgumentOutOfRangeException(nameof(perPage));
        var shown = Math.Max(0, Math.Min(page, PageCount(history.Count, size) - 1));
        return history.Reverse().Skip(shown * size).Take(size).ToList();
    }

    /// <summary>How many pages <paramref name="games"/> fill (at least one, also when there are none).</summary>
    public static int PageCount(int games, int perPage) => Math.Max(1, (Math.Max(0, games) + perPage - 1) / Math.Max(1, perPage));

    /// <summary>The average result (<see cref="GameRecord.Total"/>) of the finished games in the history, rounded; 0 without any.</summary>
    public static int AverageScore(IReadOnlyList<GameRecord> history)
    {
        var finished = (history ?? throw new ArgumentNullException(nameof(history))).Where(r => r.Ending == GameEnding.Finished).ToList();
        return finished.Count == 0 ? 0 : (int)Math.Round(finished.Average(r => (double)r.Total), MidpointRounding.AwayFromZero);
    }

    /// <summary>A history as stored: each id once, by end, at most <see cref="MaxGames"/> (the newest).</summary>
    public static IReadOnlyList<GameRecord> Order(IEnumerable<GameRecord> records)
    {
        var list = records.OrderBy(r => r.Ended).ThenBy(r => r.Id).ToList();
        return list.Count > MaxGames ? list.GetRange(list.Count - MaxGames, MaxGames) : list;
    }
}
