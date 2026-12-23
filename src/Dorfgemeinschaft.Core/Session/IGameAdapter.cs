using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Session;

/// <summary>
/// What the session logic needs from the actual game. The plugin implements it on top of
/// Dorfromantik; tests use a small deterministic model.
/// </summary>
public interface IGameAdapter
{
    /// <summary>
    /// Begins setting up a new game with this tile generator seed, played as <paramref name="settings"/>
    /// say (mode, rules) and, in a group game, with the group's progress at the game's start
    /// (unlocked rewards, challenges). Completion shows in <see cref="TryGetGenerator"/>.
    /// </summary>
    void StartNewGame(int seed, GameSettings settings, GroupStart? start);

    /// <summary>
    /// True once the game requested by <see cref="StartNewGame"/> is set up. Reports what its
    /// generator uses and a checksum of the content that decides which tiles can come up besides
    /// the seed (in Dorfromantik: unlocked rewards and the state of the challenges).
    /// </summary>
    bool TryGetGenerator(out int seed, out int increment, out int contentHash);

    /// <summary>True when a tile is waiting to be placed; false between turns and when the stack is empty.</summary>
    bool TryGetCurrentTile(out int tileSeed);

    /// <summary>
    /// Places the current tile if the position and rotation are allowed. On success reports the
    /// placement together with the game's state right after it.
    /// </summary>
    bool TryPlace(int q, int r, int rotation, out PlacementRecord placement);

    /// <summary>
    /// Whether the waiting tile may carry a heart: plain landscape only, no quest tile and none of the game's special
    /// tiles. The same in every player's game.
    /// </summary>
    bool CurrentTileTakesHeart { get; }

    /// <summary>Edges of the placed tile on this cell that match the neighbor there now (0 to 6); 0 without a tile.</summary>
    int MatchingEdges(int q, int r);
}
