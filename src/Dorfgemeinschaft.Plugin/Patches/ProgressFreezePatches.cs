using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfromantik;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Keeps challenges unchanged while <see cref="SandboxState.ProgressFrozen"/>: no challenge level
/// is fulfilled. Challenges and rewards decide which tiles a game can contain, so in multiplayer
/// they must be the same for everyone at every game; in a group game they advance for everyone
/// alike (and <see cref="RewardFreezePatch"/> holds the unlocks back until the next game).
/// </summary>
[HarmonyPatch]
internal static class ProgressFreezePatches
{
    /// <summary>
    /// Every type of challenge that brings its own fulfilment, base class included. Each is
    /// stopped at its own entry: <c>Challenge_ScorePerPlacement</c> calls the base in a loop until
    /// the challenge is fulfilled, which would never end if only the base were stopped.
    /// </summary>
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var type in ChallengeTypes())
        {
            var method = type.GetMethod(
                nameof(SessionQuest.ExecuteFulfillment),
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (method != null && !method.IsAbstract)
            {
                yield return method;
            }
        }
    }

    /// <summary>
    /// The game assembly also holds the GOG integration, whose library is not shipped with the
    /// Steam version: those types cannot be loaded and are skipped (none of them is a challenge).
    /// </summary>
    private static IEnumerable<Type> ChallengeTypes()
    {
        Type?[] types;
        try
        {
            types = typeof(SessionQuest).Assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types;
        }

        return types.Where(type => type != null && IsChallenge(type)).Select(type => type!);
    }

    private static bool IsChallenge(Type type)
    {
        try
        {
            return typeof(SessionQuest).IsAssignableFrom(type);
        }
        catch (TypeLoadException)
        {
            return false;
        }
    }

    private static bool Prefix()
    {
        if (!SandboxState.ProgressFrozen)
        {
            return true;
        }

        SandboxState.CountSkippedProgressChange();
        return false;
    }
}

/// <summary>
/// Reward changes: none while progress is frozen. During a group game an unlock takes effect at
/// once, as in a game of one's own, but only in the running game: the profile's file and Steam's
/// achievements are left alone, the group keeps it (<see cref="ProgressBridge.Capture"/>). Every
/// player's game unlocks at the same placement, because challenges advance with the same
/// placements everywhere. A game begun under the old rule only notes it for the group's next game
/// (<see cref="SandboxState.RewardsDeferred"/>).
/// </summary>
[HarmonyPatch(typeof(RewardLibrary), nameof(RewardLibrary.UpdateRewardState))]
internal static class RewardFreezePatch
{
    private static bool Prefix(RewardLibrary __instance, string id, RewardState newState)
    {
        if (SandboxState.ProgressFrozen)
        {
            SandboxState.CountSkippedProgressChange();
            return false;
        }

        if (!SandboxState.InGroupGame)
        {
            return true;
        }

        if (id == null || newState < RewardState.Hidden || newState > RewardState.Completed)
        {
            return false;
        }

        if (SandboxState.RewardsDeferred)
        {
            var state = (int)newState;
            SandboxState.DeferredRewards[id] = SandboxState.DeferredRewards.TryGetValue(id, out var known) ? System.Math.Max(known, state) : state;
            Plugin.Log.LogInfo($"Group game: reward '{id}' unlocked; this game was begun under the old rule, so it is part of the group's games from the next one on.");
        }
        else if (ProgressBridge.Unlock(__instance, id, newState))
        {
            SandboxState.UnlockedInGame.Add(id);
            Plugin.Log.LogInfo($"Group game: reward '{id}' unlocked; it takes effect in this game.");
        }

        return false;
    }
}
