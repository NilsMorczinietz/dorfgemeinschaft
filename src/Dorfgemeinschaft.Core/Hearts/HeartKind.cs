namespace Dorfgemeinschaft.Hearts;

/// <summary>What lies on a tile besides its landscape: a wooden heart, as in the board game, or none.</summary>
public enum HeartKind : byte
{
    None = 0,

    /// <summary>Worth <see cref="HeartValue.PointsPerEdge"/> for each matching edge at the end of the game.</summary>
    Red = 1,

    /// <summary>Worth twice as much.</summary>
    Gold = 2,
}

/// <summary>What a heart is worth: counted at the end of the game, with the edges that match by then.</summary>
public static class HeartValue
{
    /// <summary>Points of a red heart for each edge of its tile that matches the neighbor there.</summary>
    public const int PointsPerEdge = 20;

    /// <summary>Edges of a tile.</summary>
    public const int MaxEdges = 6;

    /// <summary>The most all hearts of a game can bring together.</summary>
    public const int MaxTotal = ((HeartStock.MaxRed * PointsPerEdge) + (HeartStock.MaxGold * 2 * PointsPerEdge)) * MaxEdges;

    public static bool IsDefined(HeartKind kind) => kind >= HeartKind.None && kind <= HeartKind.Gold;

    /// <summary>Points for one matching edge.</summary>
    public static int PerEdge(HeartKind kind) => kind switch
    {
        HeartKind.Red => PointsPerEdge,
        HeartKind.Gold => 2 * PointsPerEdge,
        _ => 0,
    };

    /// <param name="matchingEdges">Edges of the heart's tile that match; anything outside 0 to 6 counts as the nearest of them.</param>
    public static int Of(HeartKind kind, int matchingEdges) =>
        PerEdge(kind) * (matchingEdges < 0 ? 0 : matchingEdges > MaxEdges ? MaxEdges : matchingEdges);
}
