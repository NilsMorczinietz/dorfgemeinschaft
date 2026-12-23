using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Core.Tests.Support;

/// <summary>
/// Small deterministic model of the real game: tiles come from a seed, a tile may go on any free
/// cell next to an occupied one, every placement scores and shrinks the stack.
/// </summary>
internal sealed class FakeGame : IGameAdapter
{
    private readonly HashSet<(int Q, int R)> occupied = new();
    private bool started;
    private int seed;
    private int placed;
    private int score;
    private int stack;

    /// <summary>Frames the game needs before it reports ready or offers the next tile.</summary>
    public int Delay { get; set; }

    /// <summary>Makes this instance drift from the others, as a bug or a modified client would.</summary>
    public int ScoreOffset { get; set; }

    /// <summary>Simulates a client whose game ignored the host's seed.</summary>
    public int SeedOffset { get; set; }

    public int Placed => placed;

    private int wait;

    /// <summary>The group data of the last game set up; null outside group games.</summary>
    public GroupStart? LastStart { get; private set; }

    /// <summary>The settings the last game was set up with.</summary>
    public GameSettings? LastSettings { get; private set; }

    /// <summary>Sets every game up as Classic, whatever the host asked for (an old or broken copy of the mod).</summary>
    public bool IgnoresSettings { get; set; }

    public void StartNewGame(int newSeed, GameSettings settings, GroupStart? start)
    {
        LastStart = start;
        LastSettings = IgnoresSettings ? GameSettings.Classic : settings;
        seed = newSeed + SeedOffset;
        started = true;
        GamesStarted++;
        placed = 0;
        score = 0;
        stack = 20;
        occupied.Clear();
        occupied.Add((0, 0));
        wait = Delay;
    }

    /// <summary>Stands for unlocks and challenge progress; instances that differ here must not play together.</summary>
    public int ContentHash { get; set; } = 77;

    /// <summary>Makes the quest checksum of this instance drift while everything else stays equal.</summary>
    public int QuestOffset { get; set; }

    /// <summary>The next placement only comes out different, as a timing glitch would make it.</summary>
    public bool DriftOnce { get; set; }

    /// <summary>Games set up so far; more than one means the session started over to catch up.</summary>
    public int GamesStarted { get; private set; }

    public bool TryGetGenerator(out int generatorSeed, out int increment, out int contentHash)
    {
        // A group game is set up from the group's progress, like the real game.
        // Like the real game, the content depends on the group's progress and on how the game is played.
        contentHash = (LastStart != null ? LastStart.StartProgress.Hash() + ContentHash : ContentHash) + (LastSettings?.GetHashCode() ?? 0) - GameSettings.Classic.GetHashCode();
        generatorSeed = seed;
        increment = seed * 3;
        return started && Tick();
    }

    public bool TryGetCurrentTile(out int tileSeed)
    {
        tileSeed = seed + placed * 7;
        return started && stack > 0 && Tick();
    }

    public bool TryPlace(int q, int r, int rotation, out PlacementRecord placement)
    {
        placement = default;
        if (!started || stack == 0 || occupied.Contains((q, r)) || !HasNeighbour(q, r))
        {
            return false;
        }

        var tileSeed = seed + placed * 7;
        occupied.Add((q, r));
        placed++;
        score += 10 + ScoreOffset;
        stack--;
        wait = Delay;
        var drift = DriftOnce ? 1 : 0;
        DriftOnce = false;
        placement = new PlacementRecord(placed, q, r, rotation, tileSeed, isQuestTile: false, placedByPlayer: true, score, stack, placed + 3, questState: (score * 31) + placed + QuestOffset + drift);
        return true;
    }

    /// <summary>A free cell this model accepts; the same on every instance in the same state.</summary>
    public (int Q, int R) AnyValidCell() => (placed + 1, 0);

    /// <summary>Every tile but the third of a game may carry a heart (it stands for a quest tile).</summary>
    public bool CurrentTileTakesHeart => started && placed != 2;

    /// <summary>Occupied cells next to this one: in this model every edge matches.</summary>
    public int MatchingEdges(int q, int r) => !occupied.Contains((q, r)) ? 0
        : new[] { (q - 1, r), (q + 1, r), (q, r - 1), (q, r + 1) }.Count(occupied.Contains);

    private bool Tick()
    {
        if (wait > 0)
        {
            wait--;
            return false;
        }

        return true;
    }

    private bool HasNeighbour(int q, int r) =>
        occupied.Contains((q - 1, r)) || occupied.Contains((q + 1, r)) || occupied.Contains((q, r - 1)) || occupied.Contains((q, r + 1));
}
