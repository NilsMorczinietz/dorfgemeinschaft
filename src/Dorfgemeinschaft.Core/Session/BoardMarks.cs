using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;

namespace Dorfgemeinschaft.Session;

/// <summary>Where another player, now on turn, holds the tile before placing it.</summary>
public readonly struct PlayerPreview
{
    public PlayerPreview(int playerIndex, bool visible, int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        PlayerIndex = playerIndex;
        Visible = visible;
        Q = q;
        R = r;
        Rotation = rotation;
        Heart = heart;
    }

    public int PlayerIndex { get; }

    /// <summary>False while the tile is not over the board.</summary>
    public bool Visible { get; }

    public int Q { get; }

    public int R { get; }

    public int Rotation { get; }

    /// <summary>The heart on the held tile.</summary>
    public HeartKind Heart { get; }
}

/// <summary>The most recent placement on the shared board and who made it.</summary>
public readonly struct PlacementMark
{
    public PlacementMark(int playerIndex, int q, int r, int number)
    {
        PlayerIndex = playerIndex;
        Q = q;
        R = r;
        Number = number;
    }

    public int PlayerIndex { get; }

    public int Q { get; }

    public int R { get; }

    /// <summary>Counts placements in this game, so a display can tell a new mark from the last one.</summary>
    public int Number { get; }
}

/// <summary>The free spot a player who is not on turn points at.</summary>
public readonly struct PlayerPointer
{
    public PlayerPointer(int playerIndex, int q, int r)
    {
        PlayerIndex = playerIndex;
        Q = q;
        R = r;
    }

    public int PlayerIndex { get; }

    public int Q { get; }

    public int R { get; }
}

/// <summary>What the other players point at, one spot per player at most.</summary>
public sealed class PointerTable
{
    private readonly SortedDictionary<int, PlayerPointer> pointers = new SortedDictionary<int, PlayerPointer>();

    /// <summary>In seat order.</summary>
    public IReadOnlyList<PlayerPointer> Visible => pointers.Values.ToList();

    public void Apply(int playerIndex, bool visible, int q, int r)
    {
        if (visible)
        {
            pointers[playerIndex] = new PlayerPointer(playerIndex, q, r);
        }
        else
        {
            pointers.Remove(playerIndex);
        }
    }

    public void Clear(int playerIndex) => pointers.Remove(playerIndex);

    public void ClearAll() => pointers.Clear();
}

/// <summary>A ping on the board: a player wants the others to look at a spot.</summary>
public readonly struct PlayerBeacon
{
    public PlayerBeacon(int playerIndex, int q, int r, int number)
    {
        PlayerIndex = playerIndex;
        Q = q;
        R = r;
        Number = number;
    }

    public int PlayerIndex { get; }

    public int Q { get; }

    public int R { get; }

    /// <summary>Counts pings in this session, so a display can tell new ones from those it has shown.</summary>
    public int Number { get; }
}

/// <summary>The latest pings, oldest first, and the limit of one per player and second.</summary>
public sealed class BeaconLog
{
    /// <summary>A player may ping once per this many milliseconds; more are dropped.</summary>
    public const long IntervalMs = 1000;

    private const int Kept = 8;

    private readonly List<PlayerBeacon> recent = new List<PlayerBeacon>();
    private readonly Dictionary<int, long> lastByPlayer = new Dictionary<int, long>();
    private int count;

    public IReadOnlyList<PlayerBeacon> Recent => recent;

    /// <summary>Takes a ping unless the player pinged less than <see cref="IntervalMs"/> ago.</summary>
    public bool TryAdd(int playerIndex, int q, int r, long now)
    {
        if (lastByPlayer.TryGetValue(playerIndex, out var last) && now - last < IntervalMs)
        {
            return false;
        }

        lastByPlayer[playerIndex] = now;
        Add(playerIndex, q, r);
        return true;
    }

    /// <summary>Takes a ping that was already limited elsewhere (by the host).</summary>
    public void Add(int playerIndex, int q, int r)
    {
        recent.Add(new PlayerBeacon(playerIndex, q, r, ++count));
        if (recent.Count > Kept)
        {
            recent.RemoveAt(0);
        }
    }
}
