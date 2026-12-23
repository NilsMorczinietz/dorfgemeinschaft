using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfromantik;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
    private static Image? tableIcon;
    private static Vector4 ownMargin;
    private static float iconFontSize;

    /// <summary>What the start screen's corner says now; for the self-test.</summary>
    public static string ModeLabelText => modeLabel != null && modeLabel.gameModeLabel != null ? modeLabel.gameModeLabel.text : string.Empty;

    /// <summary>Every frame: the game writes the label only when a scene loads, a table opens and closes in between.</summary>
    public static void RefreshModeLabel()
    {
        if (modeLabel == null)
        {
            return;
        }

        // The game's text size setting may change while the label shows: the icon grows with it.
        if (shownAtTable != (NetGame.Active != null)
            || (shownAtTable && modeLabel.gameModeLabel != null && !Mathf.Approximately(modeLabel.gameModeLabel.fontSize, iconFontSize)))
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
        if (__instance.gameModeLabel != null)
        {
            if (shownAtTable)
            {
                // Without the mode's icon: at a table that has not started, it would be the one of the player's own game.
                __instance.gameModeLabel.text = Localizer.T(UiText.MenuEntry);
            }

            ShowTableIcon(__instance.gameModeLabel, shownAtTable);
        }
    }

    /// <summary>
    /// The two figures of the multiplayer screen's players page, where the game shows a mode's icon. The game's
    /// icons are characters of its font; this one lies in a margin of the label, which the tab's width includes.
    /// </summary>
    private static void ShowTableIcon(TextMeshProUGUI label, bool visible)
    {
        if (tableIcon == null)
        {
            var sprite = visible ? ModSprites.Get(ModSprites.PlayersHover) : null;
            if (sprite == null)
            {
                return;
            }

            var holder = new GameObject("TableIcon", typeof(Image)) { layer = label.gameObject.layer };
            holder.transform.SetParent(label.transform, false);
            tableIcon = holder.GetComponent<Image>();
            tableIcon.sprite = sprite;
            tableIcon.raycastTarget = false;
            ownMargin = label.margin;
        }

        tableIcon.gameObject.SetActive(visible);
        if (!visible)
        {
            label.margin = ownMargin;
            return;
        }

        // The figures fill 222 x 205 of the image's 256 pixels, a little above its middle (see tools/make-tab-icons.py).
        iconFontSize = label.fontSize;
        var size = iconFontSize * 1.1f;
        var border = size * 17f / 256f;
        var rect = tableIcon.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        rect.anchoredPosition = new Vector2(border - ownMargin.z, -size * 17f / 256f);
        tableIcon.color = label.color;
        label.margin = new Vector4(ownMargin.x, ownMargin.y, ownMargin.z + size - (2f * border) + (iconFontSize * 0.28f), ownMargin.w);
    }
}
