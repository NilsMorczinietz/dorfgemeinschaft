using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
/// Reward changes: none while progress is frozen; during a group game they are noted for the
/// group and take effect from its next game (<see cref="SandboxState.RewardsDeferred"/>). An unlock
/// also tells Steam's achievements, which this keeps away as well.
/// </summary>
[HarmonyPatch(typeof(RewardLibrary), nameof(RewardLibrary.UpdateRewardState))]
internal static class RewardFreezePatch
{
    private static bool Prefix(string id, RewardState newState)
    {
        if (SandboxState.ProgressFrozen)
        {
            SandboxState.CountSkippedProgressChange();
            return false;
        }

        if (!SandboxState.RewardsDeferred)
        {
            return true;
        }

        if (id != null && newState >= RewardState.Hidden && newState <= RewardState.Completed)
        {
            var state = (int)newState;
            SandboxState.DeferredRewards[id] = SandboxState.DeferredRewards.TryGetValue(id, out var known) ? System.Math.Max(known, state) : state;
            Plugin.Log.LogInfo($"Group game: reward '{id}' unlocked; it is part of the group's games from the next one on.");
        }

        return false;
    }
}
