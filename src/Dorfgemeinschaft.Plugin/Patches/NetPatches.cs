using System.Collections.Generic;
using System.Reflection;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfromantik;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// While a network game runs, the local player's input no longer changes the board directly:
/// placing a tile becomes a request to the host, and only what the host confirms is placed.
/// Without a network game every hook lets the original method run untouched, except on a shared
/// board left over from one: nobody plays on there alone (<see cref="SharedBoard.IsLeftOver"/>).
/// </summary>
[HarmonyPatch]
internal static class NetPatches
{
    /// <summary>Every placement by mouse, keyboard or gamepad ends up in this method.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TilePlacer), nameof(TilePlacer.PlaceCurrentTile))]
    private static bool BeforePlaceCurrentTile(TilePlacer __instance, TileSlot targetSlot)
    {
        if (UnityGameAdapter.IsApplying)
        {
            return true;
        }

        // A click on one of the mod's panels also reaches the game; it is not a move. A shared game
        // that is over cannot be played on alone.
        if (ModPanel.PointerIsOverPanel || SharedBoard.IsLeftOver)
        {
            return false;
        }

        var net = NetGame.Active;
        if (net == null)
        {
            return true;
        }

        net.OnLocalPlaceRequested(__instance, targetSlot);
        return false;
    }

    /// <summary>Tools (deleting tiles, filling holes, picking tiles) would change the board outside the shared game.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputRouter), nameof(InputRouter.UseTool))]
    private static bool BeforeUseTool() => NetGame.Active == null && !SharedBoard.IsLeftOver;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputRouter), nameof(InputRouter.SwitchToTool))]
    private static bool BeforeSwitchToTool(ToolId targetTool) => (NetGame.Active == null && !SharedBoard.IsLeftOver) || targetTool == ToolId.None;

    /// <summary>A player cannot throw a tile away in a shared game (the game still discards tiles that fit nowhere).</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputRouter), nameof(InputRouter.DiscardCurrentPreviewTileFromInput))]
    private static bool BeforeDiscardFromInput() => NetGame.Active == null && !SharedBoard.IsLeftOver;

    /// <summary>
    /// The game can take back one turn (<c>UndoTracker</c>). In a shared game a placed tile stays
    /// placed: undo would change the board behind the host's back. Its button is hidden as well
    /// (<see cref="UndoButton"/>).
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputRouter), nameof(InputRouter.Undo))]
    private static bool BeforeUndo() => NetGame.Active == null && !SharedBoard.IsLeftOver;
}

/// <summary>
/// While it is another player's turn, or on a shared board whose game is over
/// (<see cref="SharedBoard.IsLeftOver"/>), the local player cannot move, turn or place the tile. The
/// game has its own switch for that (<c>InteractionRestriction.tileControlsAllowed</c>, used during
/// effects). It is turned off only for the duration of each input call and put back afterwards, so
/// the game's own use of the switch is not disturbed and everything else (camera, zoom with the
/// wheel, menus) behaves as the game intends when tile controls are off.
/// </summary>
[HarmonyPatch]
internal static class TurnLockPatches
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.PlaceTileOnCurrentSlot));
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.MovePreviewTile));
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.ChangeSelectedTileSlot));
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.StopTileSlotSelectionInput));
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.RotatePreviewTile), new[] { typeof(float) });
        yield return AccessTools.Method(typeof(InputRouter), nameof(InputRouter.RotatePreviewTileOrZoom));
    }

    private static void Prefix(InputRouter __instance, out InteractionRestriction? __state)
    {
        __state = null;
        var net = NetGame.Active;
        var restriction = __instance.interactionRestriction;
        if (((net != null && !net.IsLocalTurn) || SharedBoard.IsLeftOver) && restriction != null && restriction.tileControlsAllowed)
        {
            restriction.tileControlsAllowed = false;
            __state = restriction;
        }
    }

    /// <summary>Runs also when the game's method throws, so the switch can never stay off.</summary>
    private static void Finalizer(InteractionRestriction? __state)
    {
        if (__state != null)
        {
            __state.tileControlsAllowed = true;
        }
    }
}
