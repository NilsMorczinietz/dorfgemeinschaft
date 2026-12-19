using Dorfgemeinschaft.Plugin.Groups;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// The one challenge input that differs between the players' games: whether the tile was turned
/// before it was placed. The game counts each turn of the preview tile (<c>RewardSystem.RotateTile</c>),
/// but only the player on turn turns it; the others see it turned to the end position. In network
/// games the session decides instead, the same way in every game: a tile counts as turned when it
/// is placed in another position than it was dealt in (or than the game turns it to fit by itself).
/// </summary>
internal static class RotationCount
{
    private static int dealtTile;
    private static int dealtRotation;

    /// <summary>True during network games: the game's own counting is switched off.</summary>
    public static bool BySession { get; set; }

    internal static bool Counting { get; private set; }

    /// <summary>The position the current tile was dealt in; -1 for another tile than the one dealt last.</summary>
    public static int DealtRotation(Tile tile) => tile != null && tile.GetInstanceID() == dealtTile ? dealtRotation : -1;

    internal static void Dealt(Tile tile)
    {
        dealtTile = tile.GetInstanceID();
        dealtRotation = tile.RotationIndex;
    }

    /// <summary>Counts one turn, as the game does when the player turns the tile.</summary>
    public static void Count(RewardSystem rewards)
    {
        Counting = true;
        try
        {
            rewards.RotateTile(1);
        }
        finally
        {
            Counting = false;
        }
    }
}

[HarmonyPatch(typeof(RewardSystem), nameof(RewardSystem.RotateTile))]
internal static class RotationCountPatch
{
    private static bool Prefix() => !RotationCount.BySession || RotationCount.Counting;
}

[HarmonyPatch(typeof(TilePlacer), nameof(TilePlacer.SetCurrentTile))]
internal static class DealtRotationPatch
{
    private static void Postfix(TilePlacer __instance)
    {
        if (__instance != null && __instance.CurrentTile != null)
        {
            RotationCount.Dealt(__instance.CurrentTile);
        }
    }
}

/// <summary>Notes the new-player progress right after the game has loaded the multiplayer profile at start-up.</summary>
[HarmonyPatch(typeof(RewardLibrary), nameof(RewardLibrary.SetupFromLoadedChallenges))]
internal static class ProgressBaselinePatch
{
    private static void Postfix() => ProgressBridge.CaptureBaseline("when the game loaded the profile");
}
