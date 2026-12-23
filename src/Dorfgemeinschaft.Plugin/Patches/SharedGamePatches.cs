using Dorfgemeinschaft.Plugin.Net;
using Dorfromantik;
using HarmonyLib;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// How a shared game looks different from a game alone. Display only: the game generates, deals and
/// checks every tile exactly as before, so all players stay in step and every checksum is unchanged.
/// <list type="bullet">
/// <item>A hidden stack: the game shows the next two tiles face up above the stack
/// (<c>TileStack.DisplayStack</c>, state <c>stackPreview</c>). In a shared game they lie face down on
/// the stack (state <c>stacked</c>, which hides landscape, quest marks and ground), so nobody knows
/// what comes next; the tile in hand stays visible to everyone.</item>
/// <item>Backs on the face-down tiles (<see cref="Ui.TileBacks"/>): a pattern instead of the meadow.</item>
/// <item>No undo: taking back a turn is blocked (<see cref="NetPatches"/>), and its button is hidden
/// (<see cref="UndoButton"/>).</item>
/// <item>Quiet and plain while known placements are made again in a row (<see cref="UnityGameAdapter.Hurry"/>):
/// no sounds, no score labels, no perfect-fit highlights, no wobbling neighbours, no quest effects. Dozens of
/// tiles a second would be a clatter and a flicker, and each effect costs frame time, and frames are what the
/// pace is counted in (one tile per frame). Score, quests and challenges are counted as always.</item>
/// </list>
/// </summary>
[HarmonyPatch]
internal static class SharedGamePatches
{
    private static TileStack? adjusted;
    private static Vector3 stack1Offset;
    private static Vector3 stack2Offset;

    /// <summary>
    /// The face-down tiles go onto the stack: the gaps above the stack are set to one tile's height
    /// (as when the game collapses the stack), and back to the game's values outside shared games
    /// and where the host leaves the stack open.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TileStack), nameof(TileStack.DisplayStack))]
    private static void BeforeDisplayStack(TileStack __instance)
    {
        if (NetGame.HidesStack)
        {
            if (adjusted != __instance)
            {
                adjusted = __instance;
                stack1Offset = __instance.stack1TileOffset;
                stack2Offset = __instance.stack2TileOffset;
            }

            __instance.stack2TileOffset = Vector3.zero;
            __instance.stack1TileOffset = __instance.stackedTileOffset;
        }
        else if (adjusted == __instance)
        {
            __instance.stack1TileOffset = stack1Offset;
            __instance.stack2TileOffset = stack2Offset;
            adjusted = null;
        }
    }

    /// <summary>The next tiles of the stack are shown face down (unless the host leaves the stack open).</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tile), nameof(Tile.ChangeTileState))]
    private static void BeforeChangeTileState(Tile __instance, ref TileState targetState)
    {
        // Only tiles of the stack: the game also shows reward tiles in this state (challenge effects).
        if (targetState == TileState.stackPreview && NetGame.HidesStack
            && __instance.transform.parent is { } parent && parent.GetComponent<TileStack>() != null)
        {
            targetState = TileState.stacked;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.PlaySoundAtPosition))]
    private static bool BeforeSoundAtPosition() => !UnityGameAdapter.IsHurrying;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.PlayGlobalSound))]
    private static bool BeforeGlobalSound() => !UnityGameAdapter.IsHurrying;

    /// <summary>The floating "+5": the score itself was already added by the caller.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(ScoreAddedFX), nameof(ScoreAddedFX.Appear))]
    private static bool BeforeScoreLabel(ScoreAddedFX __instance) => ShowOrDrop(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PerfectPlacementFx), nameof(PerfectPlacementFx.Play))]
    private static bool BeforePerfectPlacementFx(PerfectPlacementFx __instance) => ShowOrDrop(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Tile), nameof(Tile.StartWobble))]
    private static bool BeforeWobble() => !UnityGameAdapter.IsHurrying;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(VfxManager), nameof(VfxManager.SpawnEffectAtPosition))]
    private static bool BeforeEffect() => !UnityGameAdapter.IsHurrying;

    /// <summary>Lets an effect object play, or removes it at once while hurrying (it destroys itself only when played).</summary>
    private static bool ShowOrDrop(Component effect)
    {
        if (!UnityGameAdapter.IsHurrying)
        {
            return true;
        }

        Object.Destroy(effect.gameObject);
        return false;
    }

    /// <summary>Face-down tiles of a shared stack show a back instead of their meadow.</summary>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Tile), nameof(Tile.ChangeTileState))]
    private static void AfterChangeTileState(Tile __instance) => Ui.TileBacks.Follow(__instance);
}

/// <summary>Hides the game's undo button while a shared game runs and brings it back afterwards.</summary>
internal static class UndoButton
{
    private static UndoTracker? tracker;
    private static GameObject? hidden;
    private static float nextSearch;

    /// <summary>Every frame of a shared game; the game moves the button at game over, but never shows it again.</summary>
    public static void Hide()
    {
        if (tracker == null && Time.realtimeSinceStartup >= nextSearch)
        {
            // Once per scene: the tracker lives in the game scene.
            nextSearch = Time.realtimeSinceStartup + 1f;
            tracker = Object.FindObjectOfType<UndoTracker>();
        }

        var button = tracker != null && tracker.undoButton != null ? tracker.undoButton.gameObject : null;
        if (button != null && button.activeSelf)
        {
            button.SetActive(false);
            hidden = button;
        }
    }

    /// <summary>When the shared game is over.</summary>
    public static void Restore()
    {
        if (hidden != null)
        {
            hidden.SetActive(true);
        }

        hidden = null;
        tracker = null;
    }
}
