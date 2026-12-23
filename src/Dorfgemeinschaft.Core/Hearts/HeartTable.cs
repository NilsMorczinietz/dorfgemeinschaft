using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Recording;

namespace Dorfgemeinschaft.Hearts;

/// <summary>A heart on the board: the cell of its tile and what it is.</summary>
public readonly struct PlacedHeart
{
    public PlacedHeart(int q, int r, HeartKind kind)
    {
        Q = q;
        R = r;
        Kind = kind;
    }

    public int Q { get; }

    public int R { get; }

    public HeartKind Kind { get; }
}

/// <summary>
/// The hearts of one running game: what it began with, what is left and where the others lie. Host and guests keep
/// one each and follow the same placements.
/// </summary>
public sealed class HeartTable
{
    private readonly List<PlacedHeart> placed = new List<PlacedHeart>();

    /// <summary>What the game began with.</summary>
    public HeartStock Stock { get; private set; }

    /// <summary>What can still be placed.</summary>
    public HeartStock Left { get; private set; }

    /// <summary>In the order they were placed.</summary>
    public IReadOnlyList<PlacedHeart> Placed => placed;

    /// <summary>A game begins (or is built again) with this stock and an empty board.</summary>
    public void Begin(HeartStock stock)
    {
        Stock = stock;
        Left = stock;
        placed.Clear();
    }

    /// <summary>Notes the heart of a placement, if it has one. False, changing nothing, if there was no such heart left.</summary>
    public bool TryTake(PlacementRecord placement)
    {
        if (placement.Heart == HeartKind.None)
        {
            return true;
        }

        if (!HeartValue.IsDefined(placement.Heart) || !Left.Has(placement.Heart))
        {
            return false;
        }

        Left = Left.Without(placement.Heart);
        placed.Add(new PlacedHeart(placement.Q, placement.R, placement.Heart));
        return true;
    }

    /// <summary>What the hearts on the board are worth now, all together.</summary>
    /// <param name="matchingEdges">Edges of the tile on a cell that match its neighbors.</param>
    public int Points(Func<int, int, int> matchingEdges)
    {
        if (matchingEdges == null)
        {
            throw new ArgumentNullException(nameof(matchingEdges));
        }

        return placed.Sum(heart => HeartValue.Of(heart.Kind, matchingEdges(heart.Q, heart.R)));
    }

    /// <summary>True when these placements use no heart the stock does not have.</summary>
    public static bool Fits(HeartStock stock, IEnumerable<PlacementRecord> placements)
    {
        var table = new HeartTable();
        table.Begin(stock);
        return (placements ?? throw new ArgumentNullException(nameof(placements))).All(table.TryTake);
    }
}
