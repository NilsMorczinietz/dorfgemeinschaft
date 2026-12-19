using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Settings;
using Dorfromantik;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// What the game itself says about its modes and rules, for the lobby: whether a mode counts
/// challenges and unlocks (<c>GameMode.setupChallenges</c>), and a rule level as the game's own
/// rules screen shows it (<c>CustomModeConfiguration.GetDisplayValue</c>: "75%", "OFF", "∞").
/// Names come from the mod's texts, so they follow the mod's language; without the game's parts
/// the level stands in for its value.
/// </summary>
internal static class GameModeInfo
{
    private static readonly Dictionary<SharedMode, GameMode> Modes = new Dictionary<SharedMode, GameMode>();
    private static CustomModeConfiguration? configuration;

    public static string Name(SharedMode mode) => Localizer.T(mode switch
    {
        SharedMode.Quick => UiText.ModeQuick,
        SharedMode.Hard => UiText.ModeHard,
        SharedMode.Custom => UiText.ModeCustom,
        _ => UiText.ModeClassic,
    });

    public static string RuleName(CustomRule rule) => Localizer.T(rule switch
    {
        CustomRule.Village => UiText.RuleVillage,
        CustomRule.Forest => UiText.RuleForest,
        CustomRule.Agriculture => UiText.RuleAgriculture,
        CustomRule.Water => UiText.RuleWater,
        CustomRule.TrainTracks => UiText.RuleTrainTracks,
        CustomRule.TileStackHeight => UiText.RuleTileStack,
        CustomRule.TileLimit => UiText.RuleTileLimit,
        CustomRule.Density => UiText.RuleDensity,
        CustomRule.QuestProbability => UiText.RuleQuestProbability,
        CustomRule.QuestDifficulty => UiText.RuleQuestDifficulty,
        CustomRule.FlagQuestProbability => UiText.RuleFlagQuests,
        _ => UiText.RuleWorldBorder,
    });

    /// <summary>True when the game sets up its challenges in this mode, so that games in it can unlock rewards (unknown: true).</summary>
    public static bool HasUnlocks(SharedMode mode) => Find(mode) is not { } found || found.setupChallenges;

    /// <summary>Once per menu: what the lobby relies on, in the log (which modes unlock, whether the rules' standard is the game's).</summary>
    public static void LogFacts()
    {
        var modes = new[] { SharedMode.Classic, SharedMode.Quick, SharedMode.Hard, SharedMode.Custom }
            .Select(m => $"{m} {(Find(m) is { } found ? (found.setupChallenges ? "unlocks" : "no unlocks") : "not found")}");
        Plugin.Log.LogInfo("Game modes: " + string.Join(", ", modes) + ".");
        GameModeSetup.CheckDefaults();
    }

    /// <summary>A rule's level as the game's rules screen shows it; the level itself without the game's configuration.</summary>
    public static string RuleValue(CustomRule rule, int level)
    {
        var config = Configuration();
        if (config == null || level < SettingsCatalog.MinRuleLevel || level > SettingsCatalog.MaxRuleLevel)
        {
            return level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        try
        {
            var value = config.GetDisplayValue(GameModeSetup.RuleTypeOf(rule), level);

            // The game writes "off" in its own language; the mod's may differ.
            var off = LocalizationManager.Instance != null ? LocalizationManager.Instance.GetLocalizedValue("off").ToUpperInvariant() : null;
            return off != null && value == off ? Localizer.T(UiText.RuleOff) : value;
        }
        catch (Exception exception) when (exception is InvalidOperationException || exception is NullReferenceException || exception is IndexOutOfRangeException || exception is ArgumentException)
        {
            return level.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The changed rules of a custom game in one line ("Water 20% · Initial tile stack 60"); empty with the standard rules.</summary>
    public static string ChangedRules(GameSettings settings)
    {
        if (settings == null || settings.Mode != SharedMode.Custom)
        {
            return string.Empty;
        }

        return string.Join(" · ", SettingsCatalog.Rules
            .Where(r => settings.RuleLevel(r) != SettingsCatalog.DefaultLevel(r))
            .Select(r => RuleName(r) + " " + RuleValue(r, settings.RuleLevel(r))));
    }

    /// <summary>How many rules differ from the standard ones (0 outside the custom mode).</summary>
    public static int ChangedRuleCount(GameSettings settings) =>
        settings == null || settings.Mode != SharedMode.Custom ? 0 : SettingsCatalog.Rules.Count(r => settings.RuleLevel(r) != SettingsCatalog.DefaultLevel(r));

    private static GameMode? Find(SharedMode mode)
    {
        if (Modes.TryGetValue(mode, out var known) && known != null)
        {
            return known;
        }

        var id = GameModeSetup.GameModeOf(mode);
        var found = Resources.FindObjectsOfTypeAll<GameMode>().FirstOrDefault(m => m != null && m.id == id);
        if (found != null)
        {
            Modes[mode] = found;
        }

        return found;
    }

    private static CustomModeConfiguration? Configuration()
    {
        if (configuration == null)
        {
            configuration = Resources.FindObjectsOfTypeAll<CustomModeConfiguration>()
                .FirstOrDefault(c => c != null && c.levelConfiguration != null && c.levelConfiguration.probabilityByLevel != null);
        }

        return configuration;
    }
}
