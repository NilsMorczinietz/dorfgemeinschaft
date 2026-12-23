using System;
using System.Collections.Generic;

namespace Dorfgemeinschaft.Hearts;

/// <summary>A heart on the path: how many steps it takes and what it is.</summary>
public readonly struct HeartStage
{
    public HeartStage(int steps, HeartKind kind)
    {
        Steps = steps;
        Kind = kind;
    }

    /// <summary>Steps from the beginning of the path.</summary>
    public int Steps { get; }

    public HeartKind Kind { get; }
}

/// <summary>
/// How a group unlocks its hearts: every finished game takes it further along the path, one step for each full
/// thousand points; at certain steps a heart joins the stock every later game begins with.
/// </summary>
public static class HeartPath
{
    public const int PointsPerStep = 1_000;

    /// <summary>The hearts of the path, in the order they are reached.</summary>
    public static IReadOnlyList<HeartStage> Stages { get; } = new[]
    {
        new HeartStage(5, HeartKind.Red),
        new HeartStage(15, HeartKind.Red),
        new HeartStage(30, HeartKind.Red),
        new HeartStage(50, HeartKind.Gold),
    };

    /// <summary>Steps a finished game with this many points (its hearts included) is worth.</summary>
    public static int StepsFor(int points) => points > 0 ? points / PointsPerStep : 0;

    /// <summary>Steps after a finished game; never past the largest number a file can hold.</summary>
    public static int Advance(int steps, int points) => (int)Math.Min(int.MaxValue, (long)steps + StepsFor(points));

    /// <summary>The stock a new game begins with after so many steps.</summary>
    public static HeartStock StockAt(int steps)
    {
        int red = 0, gold = 0;
        foreach (var stage in Stages)
        {
            if (steps >= stage.Steps)
            {
                red += stage.Kind == HeartKind.Red ? 1 : 0;
                gold += stage.Kind == HeartKind.Gold ? 1 : 0;
            }
        }

        return new HeartStock(red, gold);
    }

    /// <summary>The next heart to reach; null at the end of the path.</summary>
    public static HeartStage? Next(int steps)
    {
        foreach (var stage in Stages)
        {
            if (steps < stage.Steps)
            {
                return stage;
            }
        }

        return null;
    }
}
