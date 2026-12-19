using System;
using System.Collections.Generic;
using System.Reflection;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfromantik;
using HarmonyLib;
using Steamworks;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Hooks that isolate the game from the player's real profile while <see cref="SandboxState.IsActive"/>.
/// Every hook is a no-op otherwise. Applied as one unit by <see cref="Apply"/>; if any part fails,
/// the sandbox counts as unavailable and nothing that depends on it may run.
/// </summary>
internal static class SandboxPatches
{
    /// <summary>Steam calls that change the player's stats, achievements or leaderboards.</summary>
    private static readonly string[] SteamWriteMethods =
    {
        "SetAchievement", "ClearAchievement", "SetStat", "UpdateAvgRateStat", "StoreStats", "ResetAllStats",
        "IndicateAchievementProgress", "UploadLeaderboardScore", "AttachLeaderboardUGC",
    };

    public static void Apply(Harmony harmony)
    {
        harmony.CreateClassProcessor(typeof(SaveFiles)).Patch();
        harmony.CreateClassProcessor(typeof(Preferences)).Patch();
        harmony.CreateClassProcessor(typeof(DirectPreferences)).Patch();
        harmony.CreateClassProcessor(typeof(NativePreferenceDeletes)).Patch();
        harmony.CreateClassProcessor(typeof(GameSteamWrites)).Patch();

        // Backstop below the game's own code: whatever reaches Steamworks.NET is dropped as well.
        // The game's copy of the library is stripped, so only the methods that exist are patched.
        var block = new HarmonyMethod(typeof(SandboxPatches).GetMethod(nameof(BlockWhileActive), BindingFlags.NonPublic | BindingFlags.Static));
        var blocked = 0;
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(SteamUserStats)))
        {
            if (Array.IndexOf(SteamWriteMethods, method.Name) >= 0)
            {
                harmony.Patch(method, prefix: block);
                blocked++;
            }
        }

        Plugin.Log.LogDebug($"Sandbox: {blocked} Steamworks write methods guarded.");
    }

    private static bool BlockWhileActive()
    {
        if (!SandboxState.IsActive)
        {
            return true;
        }

        SandboxState.CountBlockedSteamWrite();
        return false;
    }

    /// <summary>All save files hang off this one path.</summary>
    [HarmonyPatch(typeof(Constants), nameof(Constants.persistentDataPath), MethodType.Getter)]
    private static class SaveFiles
    {
        private static void Postfix(ref string __result)
        {
            if (SandboxState.IsActive)
            {
                __result = SandboxState.ProfilePath;
            }
        }
    }

    /// <summary>Preference writes stay in memory; reads see sandbox values first, then the real store.</summary>
    [HarmonyPatch(typeof(PlayerPrefsAccessor))]
    private static class Preferences
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.SetInt))]
        private static bool SetInt(string key, int value) => Set(key, value);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.SetFloat))]
        private static bool SetFloat(string key, float value) => Set(key, value);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.SetString))]
        private static bool SetString(string key, string value) => Set(key, value ?? string.Empty);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.GetInt))]
        private static bool GetInt(string key, int defaultValue, ref int __result) => Get(key, defaultValue, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.GetFloat))]
        private static bool GetFloat(string key, float defaultValue, ref float __result) => Get(key, defaultValue, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.GetString))]
        private static bool GetString(string key, string defaultValue, ref string __result) => Get(key, defaultValue, ref __result);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.HasKey))]
        private static bool HasKey(string key, ref bool __result)
        {
            if (!SandboxState.IsActive || !SandboxState.TryGetPreference(key, out var value))
            {
                return true;
            }

            __result = value != null;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.DeleteKey))]
        private static bool DeleteKey(string key)
        {
            if (!SandboxState.IsActive)
            {
                return true;
            }

            SandboxState.DeletePreference(key);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerPrefsAccessor.DeleteAll))]
        private static bool DeleteAll()
        {
            if (!SandboxState.IsActive)
            {
                return true;
            }

            SandboxState.DeleteAllPreferences();
            return false;
        }

        private static bool Set(string key, object value)
        {
            if (!SandboxState.IsActive)
            {
                return true;
            }

            SandboxState.SetPreference(key, value);
            return false;
        }

        private static bool Get<T>(string key, T defaultValue, ref T __result)
        {
            if (!SandboxState.IsActive || !SandboxState.TryGetPreference(key, out var value))
            {
                return true;
            }

            __result = value is T typed ? typed : defaultValue;
            return false;
        }
    }

    /// <summary>
    /// Backstop below <see cref="PlayerPrefsAccessor"/>: some of the game's code uses Unity's
    /// PlayerPrefs directly (the news notification dot, the challenge info section, the
    /// leaderboard filter, one-time clean-ups). Unity's write methods are managed and can be
    /// hooked; reads and deletes are native calls (see <see cref="NativePreferenceDeletes"/>).
    /// Found in M9: opening the news screen in the sandbox wrote <c>NewsScreenOpened</c> to the
    /// player's registry.
    /// </summary>
    [HarmonyPatch(typeof(UnityEngine.PlayerPrefs))]
    private static class DirectPreferences
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(UnityEngine.PlayerPrefs.SetInt))]
        private static bool SetInt(string key, int value) => KeepInSandbox(key, value);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(UnityEngine.PlayerPrefs.SetFloat))]
        private static bool SetFloat(string key, float value) => KeepInSandbox(key, value);

        [HarmonyPrefix]
        [HarmonyPatch(nameof(UnityEngine.PlayerPrefs.SetString))]
        private static bool SetString(string key, string value) => KeepInSandbox(key, value ?? string.Empty);

        private static bool KeepInSandbox(string key, object value)
        {
            if (!SandboxState.IsActive)
            {
                return true;
            }

            SandboxState.SetPreference(key, value);
            SandboxState.CountDirectPreferenceWrite();
            return false;
        }
    }

    /// <summary>The game's only direct calls of Unity's native preference deletes; all of them are skipped in the sandbox.</summary>
    [HarmonyPatch]
    private static class NativePreferenceDeletes
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            // Deletes an old key once at start-up and remembers that in another key.
            yield return AccessTools.Method(typeof(DeletePlayerPrefEntryOnce), "Start");

            // Developer tools that are part of the shipped scenes.
            yield return AccessTools.Method(typeof(ToggleGameObjectActive), "DeletePlayerPrefs");
            yield return AccessTools.Method(typeof(PlayerPrefsOrganizer), nameof(PlayerPrefsOrganizer.DeleteKey));
        }

        private static bool Prefix() => !SandboxState.IsActive;
    }

    /// <summary>The game's own entry points for achievements, stats, leaderboards and the full profile reset.</summary>
    [HarmonyPatch]
    private static class GameSteamWrites
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SteamAchievementsManager), nameof(SteamAchievementsManager.UnlockSteamAchievement));
            yield return AccessTools.Method(typeof(SteamAchievementsManager), nameof(SteamAchievementsManager.SetSteamStat));
            yield return AccessTools.Method(typeof(SteamLeaderboardManager), nameof(SteamLeaderboardManager.SetHighscore));
            yield return AccessTools.Method(typeof(SaveFileManager), nameof(SaveFileManager.HardResetEverything));
        }

        private static bool Prefix() => BlockWhileActive();
    }
}
