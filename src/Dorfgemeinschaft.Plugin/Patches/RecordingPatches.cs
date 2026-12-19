using Dorfgemeinschaft.Plugin.Recording;
using Dorfromantik;
using HarmonyLib;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Observation-only hooks that feed the <see cref="GameRecorder"/>. None of them changes
/// arguments, results or control flow of the game.
/// </summary>
[HarmonyPatch]
internal static class RecordingPatches
{
    internal static GameRecorder? Recorder { get; set; }

    /// <summary>Single choke point for every tile that ends up on the board, by player or by the game.</summary>
    [HarmonyPostfix]
    [HarmonyPatch(typeof(TilePlacer), nameof(TilePlacer.PlaceTile))]
    private static void AfterPlaceTile(TilePlacer __instance, Tile newTile, bool isPlacedByPlayer) =>
        Recorder?.TilePlaced(__instance, newTile, isPlacedByPlayer);

    /// <summary>Prefix, because the tile is gone once the original method has run.</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(TilePlacer), nameof(TilePlacer.DiscardCurrentTile))]
    private static void BeforeDiscardCurrentTile(TilePlacer __instance)
    {
        if (__instance.CurrentTile != null)
        {
            Recorder?.TileDiscarded(__instance, __instance.CurrentTile);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(TilePlacer), nameof(TilePlacer.DestroyTile))]
    private static void BeforeDestroyTile(TilePlacer __instance, Tile tileToDestroy)
    {
        if (tileToDestroy != null)
        {
            Recorder?.TileDestroyed(__instance, tileToDestroy);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TilePlacementEventBroadcaster), nameof(TilePlacementEventBroadcaster.BroadcastTurnUndone))]
    private static void AfterTurnUndone(Vector3 undoneTileWorldPos) =>
        Recorder?.TurnUndone(undoneTileWorldPos);
}
