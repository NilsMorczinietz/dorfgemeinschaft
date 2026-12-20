using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Knows when a quest tile is between two of its quests. When a quest of a tile with more quests is
/// fulfilled, the game starts the next one 1.5 s later (<c>QuestWatcher.AdvanceQuestQueueAfterDelay</c>)
/// and checks it against the board at that moment; if the board already fulfils it, its reward tiles
/// are drawn then. A tile placed within those 1.5 s would come before that check in one game and after
/// it in another, and the stack would differ. So in a shared game no tile is placed while a quest
/// tile is between quests (<see cref="Net.UnityGameAdapter"/>): on every computer the next quest
/// starts first, at any pace.
/// </summary>
[HarmonyPatch(typeof(QuestWatcher))]
internal static class QuestAdvancePatch
{
    private static readonly List<QuestWatcher> Waiting = new List<QuestWatcher>();

    /// <summary>True while some quest tile waits to start its next quest.</summary>
    public static bool Pending
    {
        get
        {
            // A watcher destroyed meanwhile (its tile removed, a new game) takes its timer with it.
            Waiting.RemoveAll(watcher => watcher == null);
            return Waiting.Count > 0;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch("ExecuteFulfillmentStatus")]
    private static void BeforeFulfillment(QuestWatcher __instance, out Coroutine? __state) =>
        __state = __instance.advanceAfterDelayCoroutine;

    /// <summary>A new timer for the next quest was started.</summary>
    [HarmonyPostfix]
    [HarmonyPatch("ExecuteFulfillmentStatus")]
    private static void AfterFulfillment(QuestWatcher __instance, Coroutine? __state)
    {
        if (__instance.advanceAfterDelayCoroutine != null && __instance.advanceAfterDelayCoroutine != __state
            && !Waiting.Contains(__instance))
        {
            Waiting.Add(__instance);
        }
    }

    /// <summary>The timer ran out: the next quest is watched (and checked right after).</summary>
    [HarmonyPrefix]
    [HarmonyPatch(nameof(QuestWatcher.StartWatching))]
    private static void BeforeStartWatching(QuestWatcher __instance) => Waiting.Remove(__instance);
}
