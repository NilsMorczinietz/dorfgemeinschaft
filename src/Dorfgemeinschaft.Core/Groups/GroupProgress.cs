using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Recording;

namespace Dorfgemeinschaft.Groups;

/// <summary>Where a group stands with one challenge: the level reached and the progress counted towards the next.</summary>
public readonly struct ChallengeProgress : IEquatable<ChallengeProgress>
{
    public ChallengeProgress(int level, int progress)
    {
        Level = level;
        Progress = progress;
    }

    /// <summary>-1: not unlocked yet; 0 and up: the level being worked on (equal to the level count when completed).</summary>
    public int Level { get; }

    /// <summary>Progress towards the current level; for challenges counted over several games, the running total.</summary>
    public int Progress { get; }

    public static bool operator ==(ChallengeProgress left, ChallengeProgress right) => left.Equals(right);

    public static bool operator !=(ChallengeProgress left, ChallengeProgress right) => !left.Equals(right);

    public bool Equals(ChallengeProgress other) => Level == other.Level && Progress == other.Progress;

    public override bool Equals(object? obj) => obj is ChallengeProgress other && Equals(other);

    public override int GetHashCode() => (Level * 397) ^ Progress;
}

/// <summary>
/// A group's progress in the game's terms: the state of every reward (hidden, in progress,
/// completed) and of every challenge. Progress only ever grows, so two copies are merged by taking
/// the higher value of every entry: nothing earned is lost, whoever hosts. Immutable; every value
/// is checked on construction, because copies come from other players.
/// </summary>
public sealed class GroupProgress : IEquatable<GroupProgress>
{
    public const int MaxRewards = 512;
    public const int MaxChallenges = 256;

    /// <summary>Reward states as the game numbers them: 0 hidden, 1 in progress, 2 completed.</summary>
    public const int RewardCompleted = 2;

    public const int MinLevel = -1;
    public const int MaxLevel = 64;

    /// <summary>Upper bound of a challenge counter (the game's largest target is 100 000 points in total).</summary>
    public const int MaxCounter = 1_000_000_000;

    private readonly SortedDictionary<string, int> rewards;
    private readonly SortedDictionary<int, ChallengeProgress> challenges;

    public GroupProgress(IEnumerable<KeyValuePair<string, int>> rewards, IEnumerable<KeyValuePair<int, ChallengeProgress>> challenges)
    {
        if (rewards == null)
        {
            throw new ArgumentNullException(nameof(rewards));
        }

        if (challenges == null)
        {
            throw new ArgumentNullException(nameof(challenges));
        }

        this.rewards = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in rewards)
        {
            if (!IsRewardId(entry.Key) || entry.Value < 0 || entry.Value > RewardCompleted || this.rewards.ContainsKey(entry.Key))
            {
                throw new ArgumentException("Invalid or repeated reward entry.", nameof(rewards));
            }

            this.rewards.Add(entry.Key, entry.Value);
        }

        this.challenges = new SortedDictionary<int, ChallengeProgress>();
        foreach (var entry in challenges)
        {
            if (!IsChallenge(entry.Key, entry.Value) || this.challenges.ContainsKey(entry.Key))
            {
                throw new ArgumentException("Invalid or repeated challenge entry.", nameof(challenges));
            }

            this.challenges.Add(entry.Key, entry.Value);
        }

        if (this.rewards.Count > MaxRewards || this.challenges.Count > MaxChallenges)
        {
            throw new ArgumentException("Too many entries.");
        }
    }

    /// <summary>No entries at all: every value comes from the game's new-player state.</summary>
    public static GroupProgress Empty { get; } = new GroupProgress(
        Array.Empty<KeyValuePair<string, int>>(), Array.Empty<KeyValuePair<int, ChallengeProgress>>());

    /// <summary>Reward id → state, sorted by id.</summary>
    public IReadOnlyDictionary<string, int> Rewards => rewards;

    /// <summary>Challenge id (the game's number) → level and progress, sorted by id.</summary>
    public IReadOnlyDictionary<int, ChallengeProgress> Challenges => challenges;

    /// <summary>Rewards the group has unlocked.</summary>
    public int UnlockedRewards
    {
        get
        {
            var count = 0;
            foreach (var state in rewards.Values)
            {
                count += state == RewardCompleted ? 1 : 0;
            }

            return count;
        }
    }

    /// <summary>A reward id as the game names its rewards: short, printable ASCII without spaces.</summary>
    public static bool IsRewardId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id!.Length > Net.MessageCodec.MaxStringBytes)
        {
            return false;
        }

        foreach (var c in id)
        {
            if (c <= ' ' || c > '~')
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsChallenge(int id, ChallengeProgress value) =>
        id >= 0 && id <= ushort.MaxValue && value.Level >= MinLevel && value.Level <= MaxLevel
        && value.Progress >= 0 && value.Progress <= MaxCounter;

    /// <summary>Everything either copy has reached: per entry the higher value.</summary>
    public static GroupProgress Merge(GroupProgress first, GroupProgress second)
    {
        if (first == null)
        {
            throw new ArgumentNullException(nameof(first));
        }

        if (second == null)
        {
            throw new ArgumentNullException(nameof(second));
        }

        var mergedRewards = new SortedDictionary<string, int>(first.rewards, StringComparer.Ordinal);
        foreach (var entry in second.rewards)
        {
            mergedRewards[entry.Key] = mergedRewards.TryGetValue(entry.Key, out var mine) ? Math.Max(mine, entry.Value) : entry.Value;
        }

        var mergedChallenges = new SortedDictionary<int, ChallengeProgress>(first.challenges);
        foreach (var entry in second.challenges)
        {
            mergedChallenges[entry.Key] = mergedChallenges.TryGetValue(entry.Key, out var mine)
                ? new ChallengeProgress(Math.Max(mine.Level, entry.Value.Level), Math.Max(mine.Progress, entry.Value.Progress))
                : entry.Value;
        }

        return new GroupProgress(Trim(mergedRewards, MaxRewards), Trim(mergedChallenges, MaxChallenges));
    }

    /// <summary>
    /// This progress, completed from <paramref name="baseline"/> (the game's new-player state) for
    /// every entry it does not mention, and without entries the game does not know.
    /// </summary>
    public GroupProgress CompletedFrom(GroupProgress baseline)
    {
        if (baseline == null)
        {
            throw new ArgumentNullException(nameof(baseline));
        }

        var completeRewards = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in baseline.rewards)
        {
            completeRewards[entry.Key] = rewards.TryGetValue(entry.Key, out var mine) ? mine : entry.Value;
        }

        var completeChallenges = new SortedDictionary<int, ChallengeProgress>();
        foreach (var entry in baseline.challenges)
        {
            completeChallenges[entry.Key] = challenges.TryGetValue(entry.Key, out var mine) ? mine : entry.Value;
        }

        return new GroupProgress(completeRewards, completeChallenges);
    }

    /// <summary>Checksum of every entry, for telling copies apart.</summary>
    public int Hash()
    {
        var hash = new StateHash();
        hash.Add(rewards.Count);
        foreach (var entry in rewards)
        {
            hash.Add(entry.Key).Add(entry.Value);
        }

        hash.Add(challenges.Count);
        foreach (var entry in challenges)
        {
            hash.Add(entry.Key).Add(entry.Value.Level).Add(entry.Value.Progress);
        }

        return hash.Value;
    }

    public bool Equals(GroupProgress? other)
    {
        if (other is null || rewards.Count != other.rewards.Count || challenges.Count != other.challenges.Count)
        {
            return false;
        }

        foreach (var entry in rewards)
        {
            if (!other.rewards.TryGetValue(entry.Key, out var value) || value != entry.Value)
            {
                return false;
            }
        }

        foreach (var entry in challenges)
        {
            if (!other.challenges.TryGetValue(entry.Key, out var value) || value != entry.Value)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is GroupProgress other && Equals(other);

    public override int GetHashCode() => Hash();

    /// <summary>Keeps the first entries if a merge of two full copies would exceed the limit (cannot happen with the game's data).</summary>
    private static IEnumerable<KeyValuePair<TKey, TValue>> Trim<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> entries, int limit)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (count++ >= limit)
            {
                yield break;
            }

            yield return entry;
        }
    }
}
