using System;
using System.Collections.Generic;
using System.Linq;

namespace Dorfgemeinschaft.Settings;

/// <summary>How a game is played, as the host chooses it in the lobby; the game's own modes with points.</summary>
public enum SharedMode
{
    /// <summary>Until the stack is used up; quests fill it up again. The game's Classic mode.</summary>
    Classic = 0,

    /// <summary>The game's Quick mode (fixed rules of the game, short games).</summary>
    Quick = 1,

    /// <summary>The game's Hard mode (fixed rules of the game, harder quests).</summary>
    Hard = 2,

    /// <summary>The game's Custom mode: every rule chosen by the host.</summary>
    Custom = 3,
}

/// <summary>
/// The rules of the game's Custom mode, numbered as the game numbers them (<c>CustomRuleType</c>);
/// each one has a level from <see cref="SettingsCatalog.MinRuleLevel"/> to <see cref="SettingsCatalog.MaxRuleLevel"/>.
/// </summary>
public enum CustomRule
{
    Village = 1,
    Forest = 2,
    Agriculture = 3,
    Water = 4,
    TrainTracks = 5,
    TileStackHeight = 10,
    TileLimit = 11,
    Density = 12,
    QuestProbability = 13,
    QuestDifficulty = 14,
    FlagQuestProbability = 15,
    WorldBorder = 16,
}

/// <summary>One setting: its number, the values it may take, its default and the modes it applies to.</summary>
public sealed class SettingDefinition
{
    internal SettingDefinition(int id, int min, int max, int defaultValue, Func<SharedMode, bool> appliesTo, bool isDisplayOnly = false)
    {
        Id = id;
        Min = min;
        Max = max;
        Default = defaultValue;
        AppliesTo = appliesTo;
        IsDisplayOnly = isDisplayOnly;
    }

    /// <summary>The setting's number on the wire and in files; never reused for something else.</summary>
    public int Id { get; }

    public int Min { get; }

    public int Max { get; }

    public int Default { get; }

    /// <summary>Whether the setting exists in a game of this mode (a Classic game has no rule levels).</summary>
    public Func<SharedMode, bool> AppliesTo { get; }

    /// <summary>
    /// Only what the players see, never what happens in the game: the host may still change it when an open game
    /// is continued (every other setting stays as the game was begun).
    /// </summary>
    public bool IsDisplayOnly { get; }

    public bool Allows(int value) => value >= Min && value <= Max;
}

/// <summary>
/// Every setting a game can have. A new setting (a feature of the mod that can be switched on, a
/// rule of the game) is one entry here, the code that applies it in the game and its texts. The
/// layout of messages and group files stays the same, but both hold exactly the settings of this
/// catalog: raise <see cref="Protocol.ProtocolVersion.Current"/> and <see cref="Groups.GroupCodec.FileVersion"/>
/// with every new entry (features missing in older files are read as their default). Ids are permanent.
/// </summary>
public static class SettingsCatalog
{
    /// <summary>The mode (<see cref="SharedMode"/>); every game has it.</summary>
    public const int ModeId = 1;

    /// <summary>Ids of the Custom mode's rule levels: this plus the rule's number (101–116).</summary>
    public const int RuleIdBase = 100;

    /// <summary>Ids from here on belong to features of the mod.</summary>
    public const int FeatureIdBase = 200;

    /// <summary>
    /// Whether the players have the hearts their group has unlocked (1, the default) or play without any (0). Fixed when a
    /// game begins.
    /// </summary>
    public const int HeartsId = FeatureIdBase + 1;

    /// <summary>
    /// Whether the next tiles lie face down on the stack (1, the default) or are shown as in a game of one's own (0).
    /// </summary>
    public const int HiddenStackId = FeatureIdBase + 2;

    public const int MinRuleLevel = 1;
    public const int MaxRuleLevel = 9;

    /// <summary>More entries than this are refused when read.</summary>
    public const int MaxEntries = 32;

    private static readonly SettingDefinition[] Definitions = Build();

    /// <summary>All rules of the Custom mode, in the order the game lists them in its configuration string.</summary>
    public static IReadOnlyList<CustomRule> Rules { get; } = new[]
    {
        CustomRule.Village, CustomRule.Forest, CustomRule.Agriculture, CustomRule.Water, CustomRule.TrainTracks,
        CustomRule.TileStackHeight, CustomRule.TileLimit, CustomRule.Density, CustomRule.QuestProbability,
        CustomRule.QuestDifficulty, CustomRule.FlagQuestProbability, CustomRule.WorldBorder,
    };

    /// <summary>All settings, by id.</summary>
    public static IReadOnlyList<SettingDefinition> All => Definitions;

    public static SettingDefinition? Find(int id)
    {
        foreach (var definition in Definitions)
        {
            if (definition.Id == id)
            {
                return definition;
            }
        }

        return null;
    }

    public static int RuleId(CustomRule rule) => RuleIdBase + (int)rule;

    public static bool IsMode(int value) => value >= (int)SharedMode.Classic && value <= (int)SharedMode.Custom;

    /// <summary>
    /// The level the game starts its Custom mode with (its <c>CustomRuleLevelConfiguration.defaultLevels</c>,
    /// read from game version 1.2.3.3; the plugin compares them with the running game and logs a difference).
    /// </summary>
    public static int DefaultLevel(CustomRule rule) => rule switch
    {
        CustomRule.Village => 5,
        CustomRule.Forest => 5,
        CustomRule.Agriculture => 5,
        CustomRule.Water => 4,
        CustomRule.TrainTracks => 3,
        CustomRule.TileStackHeight => 3,
        CustomRule.TileLimit => 1,
        CustomRule.Density => 5,
        CustomRule.QuestProbability => 5,
        CustomRule.QuestDifficulty => 4,
        CustomRule.FlagQuestProbability => 4,
        CustomRule.WorldBorder => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(rule)),
    };

    private static SettingDefinition[] Build()
    {
        var list = new List<SettingDefinition>
        {
            new SettingDefinition(ModeId, (int)SharedMode.Classic, (int)SharedMode.Custom, (int)SharedMode.Classic, _ => true),
        };

        foreach (var rule in new[]
        {
            CustomRule.Village, CustomRule.Forest, CustomRule.Agriculture, CustomRule.Water, CustomRule.TrainTracks,
            CustomRule.TileStackHeight, CustomRule.TileLimit, CustomRule.Density, CustomRule.QuestProbability,
            CustomRule.QuestDifficulty, CustomRule.FlagQuestProbability, CustomRule.WorldBorder,
        })
        {
            list.Add(new SettingDefinition(RuleId(rule), MinRuleLevel, MaxRuleLevel, DefaultLevel(rule), mode => mode == SharedMode.Custom));
        }

        list.Add(new SettingDefinition(HeartsId, 0, 1, 1, _ => true));
        list.Add(new SettingDefinition(HiddenStackId, 0, 1, 1, _ => true, isDisplayOnly: true));

        return list.OrderBy(d => d.Id).ToArray();
    }
}
