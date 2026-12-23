using System;

namespace Dorfgemeinschaft.Hearts;

/// <summary>Hearts the players of a game share: how many of each kind. Immutable.</summary>
public readonly struct HeartStock : IEquatable<HeartStock>
{
    public const int MaxRed = 3;
    public const int MaxGold = 1;

    public HeartStock(int red, int gold)
    {
        if (!IsValid(red, gold))
        {
            throw new ArgumentOutOfRangeException(nameof(red), "No such stock of hearts.");
        }

        Red = red;
        Gold = gold;
    }

    /// <summary>No hearts: a group that has not unlocked any, a game begun without them, or one with hearts switched off.</summary>
    public static HeartStock None => default;

    public int Red { get; }

    public int Gold { get; }

    public int Total => Red + Gold;

    public static bool IsValid(int red, int gold) => red >= 0 && red <= MaxRed && gold >= 0 && gold <= MaxGold;

    public int Count(HeartKind kind) => kind switch
    {
        HeartKind.Red => Red,
        HeartKind.Gold => Gold,
        _ => 0,
    };

    /// <summary>Whether a tile may carry this now: always true for no heart.</summary>
    public bool Has(HeartKind kind) => kind == HeartKind.None || Count(kind) > 0;

    /// <summary>The stock after one heart of this kind was taken.</summary>
    public HeartStock Without(HeartKind kind) => kind switch
    {
        HeartKind.None => this,
        HeartKind.Red => new HeartStock(Red - 1, Gold),
        HeartKind.Gold => new HeartStock(Red, Gold - 1),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// What the next press of the heart key puts on the tile in hand: none, red, gold and round again, leaving out what
    /// the stock does not have.
    /// </summary>
    public HeartKind Next(HeartKind current)
    {
        var next = current;
        do
        {
            next = next == HeartKind.Gold ? HeartKind.None : next + 1;
        }
        while (!Has(next));

        return next;
    }

    public bool Equals(HeartStock other) => Red == other.Red && Gold == other.Gold;

    public override bool Equals(object? obj) => obj is HeartStock other && Equals(other);

    public override int GetHashCode() => (Red * 31) + Gold;

    public static bool operator ==(HeartStock left, HeartStock right) => left.Equals(right);

    public static bool operator !=(HeartStock left, HeartStock right) => !left.Equals(right);

    public override string ToString() => FormattableString.Invariant($"{Red} red, {Gold} gold");
}
