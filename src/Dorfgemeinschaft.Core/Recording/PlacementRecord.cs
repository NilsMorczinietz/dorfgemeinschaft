using System;
using Dorfgemeinschaft.Hearts;

namespace Dorfgemeinschaft.Recording;

/// <summary>
/// One tile placed on the board, together with the control values needed to check
/// that a replay (or a remote client) ended up in the same state.
/// </summary>
public readonly struct PlacementRecord : IEquatable<PlacementRecord>
{
    public PlacementRecord(
        int index, int q, int r, int rotation, int tileSeed,
        bool isQuestTile, bool placedByPlayer, int score, int stackHeight, int generatedTiles, int questState,
        HeartKind heart = HeartKind.None)
    {
        Index = index;
        Q = q;
        R = r;
        Rotation = rotation;
        TileSeed = tileSeed;
        IsQuestTile = isQuestTile;
        PlacedByPlayer = placedByPlayer;
        Score = score;
        StackHeight = stackHeight;
        GeneratedTiles = generatedTiles;
        QuestState = questState;
        Heart = heart;
    }

    /// <summary>Running number of the placement within the session, starting at 0.</summary>
    public int Index { get; }

    /// <summary>Grid column.</summary>
    public int Q { get; }

    /// <summary>Grid row.</summary>
    public int R { get; }

    /// <summary>Rotation in 60° steps, 0–5.</summary>
    public int Rotation { get; }

    public int TileSeed { get; }

    public bool IsQuestTile { get; }

    /// <summary>False for tiles the game places itself (start tile, pre-placed tiles).</summary>
    public bool PlacedByPlayer { get; }

    /// <summary>Score right after the placement.</summary>
    public int Score { get; }

    /// <summary>Tiles left on the stack right after the placement.</summary>
    public int StackHeight { get; }

    /// <summary>Number of tiles the generator has produced so far.</summary>
    public int GeneratedTiles { get; }

    /// <summary>
    /// Checksum of everything quests decide right after the placement: the open quests with their
    /// targets and progress, and the counters for fulfilled and failed quests, perfect placements
    /// and the level. See the plugin's <c>GameRecorder</c> for what goes in.
    /// </summary>
    public int QuestState { get; }

    /// <summary>
    /// The heart the player put on the tile. The mod's own: the game knows nothing of it, so recordings of a game
    /// (<see cref="RecordingFormat"/>) do not have it.
    /// </summary>
    public HeartKind Heart { get; }

    /// <summary>The same placement carrying this heart.</summary>
    public PlacementRecord WithHeart(HeartKind heart) =>
        new PlacementRecord(Index, Q, R, Rotation, TileSeed, IsQuestTile, PlacedByPlayer, Score, StackHeight, GeneratedTiles, QuestState, heart);

    public bool Equals(PlacementRecord other) =>
        Index == other.Index && Q == other.Q && R == other.R && Rotation == other.Rotation
        && TileSeed == other.TileSeed && IsQuestTile == other.IsQuestTile
        && PlacedByPlayer == other.PlacedByPlayer && Score == other.Score
        && StackHeight == other.StackHeight && GeneratedTiles == other.GeneratedTiles
        && QuestState == other.QuestState && Heart == other.Heart;

    public override bool Equals(object? obj) => obj is PlacementRecord other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = Index;
            hash = (hash * 397) ^ Q;
            hash = (hash * 397) ^ R;
            hash = (hash * 397) ^ Rotation;
            hash = (hash * 397) ^ TileSeed;
            return hash;
        }
    }

    public static bool operator ==(PlacementRecord left, PlacementRecord right) => left.Equals(right);

    public static bool operator !=(PlacementRecord left, PlacementRecord right) => !left.Equals(right);
}
