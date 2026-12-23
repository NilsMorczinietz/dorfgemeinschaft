using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfromantik;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// The start screen in multiplayer mode: the corner above the mode's name shows the player's
/// highscore and leaderboard rank of the normal game. Multiplayer runs on a profile of its own and
/// never writes a highscore or a leaderboard entry, so both would only show "-" (or a stale value);
/// they are hidden. While the player hosts or sits at a table, the mode's name gives way to
/// "Multiplayer": the board behind the menu is then not a game of their own. Applied only when the game starts in multiplayer mode.
/// </summary>
[HarmonyPatch]
internal static class MultiplayerMenuPatches
{
    private static GameModeLabel? modeLabel;
    private static bool shownAtTable;

    /// <summary>What the start screen's corner says now; for the self-test.</summary>
    public static string ModeLabelText => modeLabel != null && modeLabel.gameModeLabel != null ? modeLabel.gameModeLabel.text : string.Empty;

    /// <summary>Every frame: the game writes the label only when a scene loads, a table opens and closes in between.</summary>
    public static void RefreshModeLabel()
    {
        if (modeLabel != null && shownAtTable != (NetGame.Active != null))
        {
            modeLabel.UpdateUi();
        }
    }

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

        modeLabel = __instance;
        shownAtTable = NetGame.Active != null;
        if (shownAtTable && __instance.gameModeLabel != null)
        {
            // Without the mode's icon: at a table that has not started, it would be the one of the player's own game.
            __instance.gameModeLabel.text = Localizer.T(UiText.MenuEntry);
        }
    }
}
