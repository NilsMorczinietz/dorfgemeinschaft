using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// Test runs only (<c>-dorf-fault desync@n</c>): reports the n-th placement with a wrong quest
/// checksum, once, as a game that drifted would. The game itself is not touched; the session
/// notices the difference and has to rebuild the game from the host's record.
/// </summary>
internal sealed class FaultInjectingAdapter : IGameAdapter
{
    private readonly IGameAdapter game;
    private readonly int faultAt;
    private int placements;

    public FaultInjectingAdapter(IGameAdapter game, int faultAt)
    {
        this.game = game;
        this.faultAt = faultAt;
    }

    /// <summary>True once the fault has been reported.</summary>
    public bool Injected { get; private set; }

    public void StartNewGame(int seed, Dorfgemeinschaft.Settings.GameSettings settings, Dorfgemeinschaft.Groups.GroupStart? start) => game.StartNewGame(seed, settings, start);

    public bool TryGetGenerator(out int seed, out int increment, out int contentHash) => game.TryGetGenerator(out seed, out increment, out contentHash);

    public bool TryGetCurrentTile(out int tileSeed) => game.TryGetCurrentTile(out tileSeed);

    public bool CurrentTileTakesHeart => game.CurrentTileTakesHeart;

    public int MatchingEdges(int q, int r) => game.MatchingEdges(q, r);

    public bool TryPlace(int q, int r, int rotation, out PlacementRecord placement)
    {
        if (!game.TryPlace(q, r, rotation, out placement))
        {
            return false;
        }

        if (!Injected && ++placements == faultAt)
        {
            Injected = true;
            placement = new PlacementRecord(
                placement.Index, placement.Q, placement.R, placement.Rotation, placement.TileSeed, placement.IsQuestTile,
                placement.PlacedByPlayer, placement.Score, placement.StackHeight, placement.GeneratedTiles, placement.QuestState ^ 1);
            Plugin.Log.LogWarning($"Net: test fault injected, placement {placement.Index} reported with a wrong quest checksum.");
        }

        return true;
    }
}
