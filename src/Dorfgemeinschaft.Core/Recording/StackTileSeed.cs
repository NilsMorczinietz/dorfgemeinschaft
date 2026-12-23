namespace Dorfgemeinschaft.Recording;

/// <summary>
/// The seed of a tile the game puts into the stack in place of another one during a game (the
/// special tile it hands out at score thresholds). The game seeds it from the clock, so every
/// player's copy would differ; in a shared game it is seeded from what all games agree on instead.
/// Saved games are rebuilt by placing their tiles again, so this formula must never change.
/// </summary>
public static class StackTileSeed
{
    /// <summary>The value the game reads as "seed from the clock"; never returned.</summary>
    private const int FromClock = -1;

    public static int Of(int generatorSeed, int generatedTiles, int score, int stackIndex)
    {
        var seed = new StateHash().Add(generatorSeed).Add(generatedTiles).Add(score).Add(stackIndex).Value;
        return seed == FromClock ? 0 : seed;
    }
}
