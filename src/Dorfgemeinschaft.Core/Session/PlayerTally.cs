using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Recording;

namespace Dorfgemeinschaft.Session;

/// <summary>What one player added to a game: the tiles they placed and the points those placements brought.</summary>
public readonly struct PlayerTally : IEquatable<PlayerTally>
{
    public PlayerTally(string name, int tiles, int points)
    {
        if (string.IsNullOrEmpty(name) || tiles < 0 || points < 0)
        {
            throw new ArgumentException("Invalid tally.");
        }

        Name = name;
        Tiles = tiles;
        Points = points;
    }

    public string Name { get; }

    public int Tiles { get; }

    /// <summary>Score gained with this player's placements (quests they completed included).</summary>
    public int Points { get; }

    public bool Equals(PlayerTally other) => Name == other.Name && Tiles == other.Tiles && Points == other.Points;

    public override bool Equals(object? obj) => obj is PlayerTally other && Equals(other);

    public override int GetHashCode() => ((Name?.GetHashCode() ?? 0) * 397) ^ (Tiles * 31) ^ Points;

    public static bool operator ==(PlayerTally left, PlayerTally right) => left.Equals(right);

    public static bool operator !=(PlayerTally left, PlayerTally right) => !left.Equals(right);

    public override string ToString() => $"{Name} {Tiles} {Points}";
}

/// <summary>Counts a game's placements per player, for the statistics at its end.</summary>
public static class GameTally
{
    /// <summary>Players listed at most: more than a table seats, and what fits into one packet.</summary>
    public const int MaxEntries = 6;

    /// <summary>
    /// Tiles and points per player, in the order they first placed a tile. A placement's points
    /// are the score it added (the score is the game's running total). Placements of an unknown
    /// player (empty name) count for nobody. With more players than <see cref="MaxEntries"/> the
    /// ones with the most tiles are kept.
    /// </summary>
    public static IReadOnlyList<PlayerTally> Count(IReadOnlyList<PlacementRecord> moves, IReadOnlyList<string> placers)
    {
        if (moves == null)
        {
            throw new ArgumentNullException(nameof(moves));
        }

        if (placers == null)
        {
            throw new ArgumentNullException(nameof(placers));
        }

        var order = new List<string>();
        var tiles = new Dictionary<string, int>(StringComparer.Ordinal);
        var points = new Dictionary<string, long>(StringComparer.Ordinal);
        var previous = 0;
        for (var i = 0; i < moves.Count; i++)
        {
            var gained = Math.Max(0L, (long)moves[i].Score - previous);
            previous = moves[i].Score;
            var name = i < placers.Count ? placers[i] : string.Empty;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            if (tiles.TryGetValue(name, out var count))
            {
                tiles[name] = count + 1;
                points[name] += gained;
            }
            else
            {
                order.Add(name);
                tiles[name] = 1;
                points[name] = gained;
            }
        }

        var kept = new HashSet<string>(
            order.Select((name, index) => (name, index)).OrderByDescending(e => tiles[e.name]).ThenBy(e => e.index).Take(MaxEntries).Select(e => e.name),
            StringComparer.Ordinal);
        return order.Where(kept.Contains).Select(n => new PlayerTally(n, tiles[n], (int)Math.Min(int.MaxValue, points[n]))).ToList();
    }
}
