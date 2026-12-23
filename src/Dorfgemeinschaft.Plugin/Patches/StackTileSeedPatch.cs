using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Recording;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// The game puts tiles into the running stack in place of others (<c>TileStack.ReplaceStackedTile</c>):
/// above all the special tile (the water train station) once the score passes a threshold
/// (<c>SpecialTileSpawner</c>). It seeds the new tile from the clock (<c>Tile.InitializeSeed(-1)</c>),
/// so in a shared game every player would get another tile and the placement of it would never match.
/// In network games the seed comes from what every game agrees on at that moment instead
/// (<see cref="StackTileSeed"/>), also when a continued game is placed again.
/// </summary>
[HarmonyPatch]
internal static class StackTileSeedPatch
{
    private static int? pendingSeed;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(TileStack), nameof(TileStack.ReplaceStackedTile))]
    private static void BeforeReplace(TileStack __instance, int stackIndex, bool randomizeSeed)
    {
        pendingSeed = null;
        var generator = __instance != null ? __instance.tileGenerator : null;
        var rewards = __instance != null ? __instance.rewardSystem : null;
        if (!randomizeSeed || NetGame.Active == null || generator == null || rewards == null)
        {
            return;
        }

        pendingSeed = StackTileSeed.Of(generator.TileGenerationSeed, generator.GeneratedTileCount, rewards.Score, stackIndex);
    }

    /// <summary>Runs also when the game's method throws, so no later tile picks up the seed.</summary>
    [HarmonyFinalizer]
    [HarmonyPatch(typeof(TileStack), nameof(TileStack.ReplaceStackedTile))]
    private static void AfterReplace() => pendingSeed = null;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tile), nameof(Tile.InitializeSeed))]
    private static void BeforeInitializeSeed(ref int overwriteSeed)
    {
        if (overwriteSeed == -1 && pendingSeed.HasValue)
        {
            overwriteSeed = pendingSeed.Value;
            pendingSeed = null;
        }
    }
}
