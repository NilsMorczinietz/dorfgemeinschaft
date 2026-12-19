using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Settings;
using Dorfromantik;
using HarmonyLib;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Patches;

/// <summary>
/// Sets up a network game in the mode the host chose. Classic needs nothing beyond the seed. The
/// modes with rules (Quick, Hard, Custom) are set up by the game from <c>CustomModeConfiguration</c>
/// (<c>SaveLoadSystem.SetupNewGame</c> → <c>SetupFromConfigString</c> → <c>CustomModeInitializer</c>):
/// Quick and Hard with the game's own fixed rules and a random seed, Custom with the rules the player
/// last chose. While a network game is being set up, the seed is the shared one instead, and Custom
/// gets the host's rules, encoded the way the game's own rules screen encodes them.
/// </summary>
[HarmonyPatch]
internal static class GameModeSetup
{
    /// <summary>The network game being set up; null otherwise (the player's own games stay untouched).</summary>
    internal static Request? Pending { get; set; }

    internal static GameModeId GameModeOf(SharedMode mode) => mode switch
    {
        SharedMode.Classic => GameModeId.Classic,
        SharedMode.Quick => GameModeId.Quick,
        SharedMode.Hard => GameModeId.Hard,
        SharedMode.Custom => GameModeId.Custom,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    internal static CustomRuleType RuleTypeOf(CustomRule rule) => (CustomRuleType)(int)rule;

    /// <summary>
    /// After the game is set up: null when it runs in the mode asked for (and, for Custom, with
    /// exactly the host's rules), else what went wrong.
    /// </summary>
    internal static string? Verify(GameSettings settings)
    {
        var session = OverwritingSingleton<GameSession>.Instance;
        var actual = session != null && session.GameMode != null ? session.GameMode.id : GameModeId.Undefined;
        if (actual != GameModeOf(settings.Mode))
        {
            return $"the game was set up in the mode {actual} instead of {settings.Mode}";
        }

        if (settings.Mode != SharedMode.Custom)
        {
            return null;
        }

        var configuration = Configuration();
        if (configuration == null)
        {
            return "the game has no configuration for its custom mode";
        }

        foreach (var rule in SettingsCatalog.Rules)
        {
            var level = configuration.GetCurrentLevel(RuleTypeOf(rule));
            if (level != settings.RuleLevel(rule))
            {
                return $"the game set up the rule {rule} at level {level} instead of {settings.RuleLevel(rule)}";
            }
        }

        return null;
    }

    /// <summary>The rule levels the game runs with, for the content fingerprint.</summary>
    internal static IEnumerable<string> RuleEntries()
    {
        var configuration = Configuration();
        if (configuration == null || configuration.currentLevels == null)
        {
            yield return "rules:none";
            yield break;
        }

        foreach (var level in configuration.currentLevels)
        {
            if (level != null)
            {
                yield return "rule:" + ((int)level.ruleType).ToString(CultureInfo.InvariantCulture) + "=" + level.value.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// The levels the game itself starts its Custom mode with; differences to <see cref="SettingsCatalog.DefaultLevel"/>
    /// (another game version) are logged, the catalog's stay in use so that every player has the same.
    /// </summary>
    internal static void CheckDefaults()
    {
        var configuration = Configuration();
        if (configuration == null || configuration.levelConfiguration == null)
        {
            return;
        }

        var different = SettingsCatalog.Rules
            .Where(r => configuration.GetDefaultLevel(RuleTypeOf(r)) != SettingsCatalog.DefaultLevel(r))
            .Select(r => $"{r} {configuration.GetDefaultLevel(RuleTypeOf(r))}")
            .ToList();
        if (different.Count > 0)
        {
            Plugin.Log.LogWarning($"Custom mode: the game's default levels differ from the mod's ({string.Join(", ", different)}).");
        }
        else
        {
            Plugin.Log.LogInfo("Custom mode: the game's default levels are the mod's.");
        }
    }

    private static CustomModeConfiguration? Configuration() =>
        Resources.FindObjectsOfTypeAll<CustomModeConfiguration>().FirstOrDefault(c => c != null && c.currentLevels != null && c.currentLevels.Count > 0);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CustomModeConfiguration), nameof(CustomModeConfiguration.SetupFromConfigString))]
    private static void BeforeSetupFromConfigString(CustomModeConfiguration __instance, ref string newConfigString, ref int newSeed)
    {
        var request = Pending;
        if (request == null)
        {
            return;
        }

        newSeed = request.Seed;
        if (request.Settings.Mode == SharedMode.Custom && __instance.numberConverter != null)
        {
            newConfigString = ConfigString(__instance.numberConverter, request.Seed, request.Settings);
        }

        Plugin.Log.LogInfo($"Mode set-up: {request.Settings.Describe()}, shared seed.");
    }

    /// <summary>The game's configuration string for these rules: the seed, then the levels as two numbers (see <c>CustomModeData.GetRuleIntegers</c>).</summary>
    private static string ConfigString(NumberSystemConverter converter, int seed, GameSettings settings)
    {
        int Level(CustomRule rule) => settings.RuleLevel(rule);
        var first = (100_000_000 * Level(CustomRule.Village)) + (10_000_000 * Level(CustomRule.Forest)) + (1_000_000 * Level(CustomRule.Agriculture))
            + (100_000 * Level(CustomRule.Water)) + (10_000 * Level(CustomRule.TrainTracks)) + (1_000 * Level(CustomRule.TileStackHeight))
            + (100 * Level(CustomRule.TileLimit)) + (10 * Level(CustomRule.Density)) + Level(CustomRule.QuestProbability);
        var second = (100_000_000 * Level(CustomRule.QuestDifficulty)) + (10_000_000 * Level(CustomRule.FlagQuestProbability)) + (1_000_000 * Level(CustomRule.WorldBorder));
        return converter.EncodeNumber(seed, 6) + converter.EncodeNumber(first, 6, alsoEncodeNegativeNumbers: false)
            + converter.EncodeNumber(second, 6, alsoEncodeNegativeNumbers: false);
    }

    /// <summary>A network game being set up: its shared seed and how it is played.</summary>
    internal sealed class Request
    {
        public Request(int seed, GameSettings settings)
        {
            Seed = seed;
            Settings = settings;
        }

        public int Seed { get; }

        public GameSettings Settings { get; }
    }
}
