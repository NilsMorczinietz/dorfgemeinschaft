using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Makes new games start with a chosen tile generator seed instead of a time-based one: the
/// autopilot needs repeatable games, a network game needs the same game on every machine.
/// </summary>
[HarmonyPatch]
internal static class GeneratorSeedPatch
{
    /// <summary>Seed for every new game from now on; null leaves the choice to the game.</summary>
    internal static int? NewGameSeed { get; set; }

    /// <summary>The game has this override built in (<c>debug_OverwriteSeed</c>, -1 = off); it only applies to new games.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TileGenerator), nameof(TileGenerator.Setup))]
    private static void BeforeGeneratorSetup(TileGenerator __instance, SaveGameData_003 loadedGame)
    {
        if (NewGameSeed.HasValue && loadedGame == null)
        {
            __instance.debug_OverwriteSeed = NewGameSeed.Value;
        }
    }
}
