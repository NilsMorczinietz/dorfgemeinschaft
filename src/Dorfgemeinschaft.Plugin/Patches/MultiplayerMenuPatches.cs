using Dorfromantik;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// The start screen in multiplayer mode: the corner above the mode's name shows the player's
/// highscore and leaderboard rank of the normal game. Multiplayer runs on a profile of its own and
/// never writes a highscore or a leaderboard entry, so both would only show "-" (or a stale value);
/// they are hidden. Applied only when the game starts in multiplayer mode.
/// </summary>
[HarmonyPatch]
internal static class MultiplayerMenuPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameModeLabel), "UpdateUi")]
    private static void AfterUpdateUi(GameModeLabel __instance)
    {
        if (__instance.highscoreContainer != null)
        {
            __instance.highscoreContainer.SetActive(false);
        }

        if (__instance.leaderboardContainer != null)
        {
            __instance.leaderboardContainer.SetActive(false);
        }
    }
}
