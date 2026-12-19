using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// The lobby before a game, in three pages: the table (mode tabs like over the game's own mode
/// pages, the players, what the next game will be, the buttons), the custom rules with the game's
/// sliders, and the group's history. The host chooses, everyone sees the same.
/// </summary>
internal sealed partial class SteamLobby
{
    /// <summary>Games per page of the history: with the summary and two rows of buttons, the screen is full.</summary>
    private const int HistoryPerPage = 6;

    /// <summary>The modes a group can play together, in the order of the game's tabs.</summary>
    private static readonly SharedMode[] TableModes = { SharedMode.Classic, SharedMode.Quick, SharedMode.Hard, SharedMode.Custom };

    /// <summary>The landscape, as the game's "Probabilities" column.</summary>
    private static readonly CustomRule[] LandscapeRules =
    {
        CustomRule.Village, CustomRule.Forest, CustomRule.Agriculture, CustomRule.Water, CustomRule.TrainTracks, CustomRule.Density,
    };

    /// <summary>The course of the game, as the game's "Other" column.</summary>
    private static readonly CustomRule[] CourseRules =
    {
        CustomRule.TileStackHeight, CustomRule.TileLimit, CustomRule.QuestProbability, CustomRule.QuestDifficulty, CustomRule.FlagQuestProbability, CustomRule.WorldBorder,
    };

    private static readonly Random RuleDice = new Random();

    private LobbyPage lobbyPage;
    private int historyPage;
    private GameRecord? shownGame;
    private bool askNewGame;

    private enum LobbyPage
    {
        Table,
        Rules,
        History,
    }

    /// <summary>The lobby: one of its pages.</summary>
    private void AddLobby(MenuContent content, ILobbyView net, string title)
    {
        var group = net.LobbyGroup;
        if (lobbyPage == LobbyPage.Rules && net.LobbyPlan != null && net.LobbySettings.Mode == SharedMode.Custom)
        {
            AddRulesPage(content, net);
            return;
        }

        if (lobbyPage == LobbyPage.History && group != null)
        {
            AddHistoryPage(content, group, net.Everything);
            return;
        }

        lobbyPage = LobbyPage.Table;
        shownGame = null;
        AddTable(content, net, title);
    }

    /// <summary>Back to the table, as after a game or when the lobby is left.</summary>
    private void ResetLobbyPages()
    {
        lobbyPage = LobbyPage.Table;
        historyPage = 0;
        shownGame = null;
        askNewGame = false;
    }

    private void AddTable(MenuContent content, ILobbyView net, string title)
    {
        var settings = net.LobbySettings;
        var known = net.LobbyPlan != null;
        if (known)
        {
            content.ModeTabs(ModeTabs(net, settings));
        }

        content.Title(title);
        AddSeats(content, net);
        AddAbsentMembers(content, net);
        if (known)
        {
            content.Text(ModeLine(net, settings));
        }

        if (net.OpenGameSetAside && net.LobbyGroup?.Open is { } setAside)
        {
            content.Text(Localizer.F(UiText.OpenGameSetAside, setAside.Length));
        }

        if (net.IsHost)
        {
            AddHostChoices(content, net, settings);
        }
        else
        {
            AddGuestChoices(content, net, settings);
        }
    }

    /// <summary>The tabs: the host picks a mode with them; a chosen custom mode opens its rules again (for everyone).</summary>
    private MenuModeTab[] ModeTabs(ILobbyView net, GameSettings settings)
    {
        var choose = net.IsHost && net.CanChooseSettings;
        return TableModes.Select(mode =>
        {
            var selected = mode == settings.Mode;
            Action? click = choose ? () => ChooseMode(net, mode)
                : selected && mode == SharedMode.Custom ? () => lobbyPage = LobbyPage.Rules
                : null;
            return new MenuModeTab(mode, GameModeInfo.Name(mode), selected, click);
        }).ToArray();
    }

    /// <summary>Host: a tab was chosen. The custom mode opens its rules, the ones chosen last (or the standard ones).</summary>
    private void ChooseMode(ILobbyView net, SharedMode mode)
    {
        var current = net.LobbySettings;
        if (mode != current.Mode)
        {
            net.ChooseSettings(current.WithMode(mode, net.RememberedRules));
        }

        if (mode == SharedMode.Custom)
        {
            lobbyPage = LobbyPage.Rules;
        }
    }

    /// <summary>One line on what the next game will be: the open game that is continued, or the chosen mode in short.</summary>
    private static string ModeLine(ILobbyView net, GameSettings settings)
    {
        if (net.LobbyPlan == GroupPlan.Continue && net.LobbyGroup?.Open is { } open)
        {
            return Localizer.F(UiText.LobbyOpenGame, GameModeInfo.Name(open.Settings.Mode), open.Length, open.Score);
        }

        var changed = GameModeInfo.ChangedRuleCount(settings);
        var about = settings.Mode switch
        {
            SharedMode.Quick => Localizer.T(UiText.ModeAboutQuick),
            SharedMode.Hard => Localizer.T(UiText.ModeAboutHard),
            SharedMode.Custom when changed == 0 => Localizer.T(UiText.ModeAboutCustomStandard),
            SharedMode.Custom => Localizer.F(UiText.ModeAboutCustomChanged, changed, SettingsCatalog.Rules.Count),
            _ => Localizer.T(UiText.ModeAboutClassic),
        };
        var line = Localizer.F(UiText.ModeLine, GameModeInfo.Name(settings.Mode), about);
        return GameModeInfo.HasUnlocks(settings.Mode) ? line : line + " " + Localizer.T(UiText.ModeNoUnlocks);
    }

    private void AddHostChoices(MenuContent content, ILobbyView net, GameSettings settings)
    {
        var waiting = net.WaitingForGroups;
        var canStart = net.CanStartGame && !waiting;
        var start = new PanelButton(Localizer.T(UiText.StartGame), net.StartGame, canStart);
        if (net.LobbyPlan == GroupPlan.Continue)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.ContinueGame), net.StartGame, canStart),
                new PanelButton(Localizer.T(UiText.NewGame), () => askNewGame = true, !waiting));
        }
        else if (net.OpenGameSetAside)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.KeepOpenGame), net.KeepOpenGame, !waiting), start);
        }
        else if (settings.Mode == SharedMode.Custom)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.AdjustRules), () => lobbyPage = LobbyPage.Rules), start);
        }
        else
        {
            content.Buttons(start);
        }

        content.Buttons(
            new PanelButton(Localizer.T(UiText.InviteFriends), Invite, net.PlayerCount < MaxPlayers),
            HistoryButton(net));

        // The group was chosen on its card; only groups beyond the cards need the lobby's switch.
        var leave = new PanelButton(Localizer.T(UiText.Leave), net.Leave);
        if ((gallery?.Groups ?? Groups()).Count > MaxGroupCards)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.ChangeGroup), net.ChangeGroup, !waiting), leave);
        }
        else
        {
            content.Buttons(UnlocksButton(net) is { } unlocks ? new[] { unlocks, leave } : new[] { leave });
        }

        if (waiting)
        {
            content.Text(Localizer.T(UiText.GroupsSyncing));
        }

        if (askNewGame && net.LobbyPlan == GroupPlan.Continue && net.LobbyGroup?.Open is { } open)
        {
            content.Dialog = new PopupContent(
                Localizer.T(UiText.NewGameQuestion),
                Localizer.F(UiText.NewGameQuestionText, open.Length, open.Score),
                new PanelButton(Localizer.T(UiText.Back), () => askNewGame = false),
                new PanelButton(Localizer.T(UiText.NewGame), () =>
                {
                    askNewGame = false;
                    net.PlanNewGame();
                }))
            {
                Cancel = () => askNewGame = false,
            };
        }
        else
        {
            askNewGame = false;
        }
    }

    private void AddGuestChoices(MenuContent content, ILobbyView net, GameSettings settings)
    {
        content.Text(Localizer.T(UiText.WaitingForHost));
        var leave = new PanelButton(Localizer.T(UiText.Leave), net.Leave);
        if (net.LobbyPlan == null)
        {
            content.Buttons(leave);
            return;
        }

        var history = HistoryButton(net);
        var unlocks = UnlocksButton(net);
        if (settings.Mode == SharedMode.Custom)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.ViewRules), () => lobbyPage = LobbyPage.Rules), history);
            content.Buttons(unlocks is { } shown ? new[] { shown, leave } : new[] { leave });
        }
        else
        {
            content.Buttons(unlocks is { } shown ? new[] { history, shown } : new[] { history });
            content.Buttons(leave);
        }
    }

    /// <summary>The group's history; there is none to show before its first game.</summary>
    private PanelButton HistoryButton(ILobbyView net) =>
        new PanelButton(Localizer.T(UiText.History), () =>
        {
            lobbyPage = LobbyPage.History;
            historyPage = 0;
        }, net.LobbyGroup is { } group && (group.History.Count > 0 || group.GamesFinished > 0));

    /// <summary>The game's rewards screen with the group's state (<c>NetGame.ShowLobbyProgress</c>); not without the game's menu.</summary>
    private PanelButton? UnlocksButton(ILobbyView net) =>
        net.LobbyPlan != null && !menu.GaveUp ? new PanelButton(Localizer.T(UiText.ShowUnlocks), () => menu.OpenRewards()) : null;

    private void AddRulesPage(MenuContent content, ILobbyView net)
    {
        var settings = net.LobbySettings;
        var editable = net.IsHost && net.CanChooseSettings;
        content.Title(GameModeInfo.Name(SharedMode.Custom));

        // Only the host's open game needs a word: its sliders are locked although the host chooses.
        if (net.IsHost && !editable)
        {
            content.Text(Localizer.T(UiText.RulesHintOpenGame));
        }

        MenuRule Rule(CustomRule rule)
        {
            var level = settings.RuleLevel(rule);
            Action<int>? change = editable ? chosen => ChangeRule(net, rule, chosen) : null;
            return new MenuRule(rule, GameModeInfo.RuleName(rule), GameModeInfo.RuleValue(rule, level), level, change);
        }

        content.Rules(
            new MenuRuleColumn(Localizer.T(UiText.RulesColumnFrequency), LandscapeRules.Select(Rule).ToArray()),
            new MenuRuleColumn(Localizer.T(UiText.RulesColumnOther), CourseRules.Select(Rule).ToArray()));

        var done = new PanelButton(Localizer.T(editable ? UiText.RulesDone : UiText.Back), () => lobbyPage = LobbyPage.Table);
        if (editable)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.RulesStandard), () => net.ChooseSettings(GameSettings.ForMode(SharedMode.Custom)), !settings.HasDefaultRules),
                new PanelButton(Localizer.T(UiText.RulesRandom), () => net.ChooseSettings(RandomRules())),
                done);
        }
        else
        {
            content.Buttons(done);
        }
    }

    /// <summary>Host: one rule moved; ignored when it no longer applies (the mode changed meanwhile).</summary>
    private static void ChangeRule(ILobbyView net, CustomRule rule, int level)
    {
        var current = net.LobbySettings;
        if (current.Mode == SharedMode.Custom && level >= SettingsCatalog.MinRuleLevel && level <= SettingsCatalog.MaxRuleLevel)
        {
            net.ChooseSettings(current.WithRule(rule, level));
        }
    }

    /// <summary>Every rule at a random level, like the game's "Randomize".</summary>
    private static GameSettings RandomRules() =>
        SettingsCatalog.Rules.Aggregate(
            GameSettings.ForMode(SharedMode.Custom),
            (settings, rule) => settings.WithRule(rule, RuleDice.Next(SettingsCatalog.MinRuleLevel, SettingsCatalog.MaxRuleLevel + 1)));

    private void AddHistoryPage(MenuContent content, Group group, GroupProgress everything)
    {
        var history = group.History;
        content.Title(Localizer.T(UiText.History));
        var summary = history.Count == 0 && group.GamesFinished == 0
            ? Localizer.T(UiText.HistoryEmpty)
            : Localizer.F(UiText.HistorySummary, group.GamesFinished, group.BestScore, GameHistory.AverageScore(history));
        content.Text(summary + "\n" + Localizer.F(UiText.HistoryUnlocked, group.Progress.CompletedFrom(everything).UnlockedRewards, everything.Rewards.Count));

        var pages = GameHistory.PageCount(history.Count, HistoryPerPage);
        historyPage = Math.Max(0, Math.Min(historyPage, pages - 1));
        foreach (var record in GameHistory.Page(history, historyPage, HistoryPerPage))
        {
            var finished = record.Ending == GameEnding.Finished;
            var shown = record;
            content.Row(new MenuRow(
                record.Settings.Mode,
                Day(record.Ended),
                finished ? Localizer.F(UiText.HistoryRowFinished, record.Score, record.Tiles) : Localizer.F(UiText.HistoryRowAbandoned, record.Score),
                faded: !finished,
                () => shownGame = shown));
        }

        if (pages > 1)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.HistoryNewer), () => historyPage--, historyPage > 0),
                new PanelButton(Localizer.T(UiText.HistoryOlder), () => historyPage++, historyPage < pages - 1));
        }

        var back = new PanelButton(Localizer.T(UiText.Back), () =>
        {
            lobbyPage = LobbyPage.Table;
            shownGame = null;
        });
        content.Buttons(!menu.GaveUp ? new[] { new PanelButton(Localizer.T(UiText.ShowUnlocks), () => menu.OpenRewards()), back } : new[] { back });

        if (shownGame != null && history.Any(r => r.Id == shownGame.Id))
        {
            content.Dialog = GameDetails(shownGame);
        }
        else
        {
            shownGame = null;
        }
    }

    /// <summary>One game of the history in the game's question panel: how it ended, how well, with which rules, who added what.</summary>
    private PopupContent GameDetails(GameRecord record)
    {
        var lines = new List<string>
        {
            Localizer.F(record.Ending == GameEnding.Finished ? UiText.HistoryFinishedAt : UiText.HistoryAbandonedAt, Day(record.Ended), Clock(record.Ended)),
            Localizer.F(UiText.HistoryResult, record.Score, record.Tiles, record.Unlocked),
        };
        if (record.Settings.Mode == SharedMode.Custom)
        {
            var rules = GameModeInfo.ChangedRules(record.Settings);
            lines.Add(Localizer.F(UiText.HistoryRules, rules.Length > 0 ? rules : Localizer.T(UiText.ModeAboutCustomStandard)));
        }

        foreach (var player in record.Players)
        {
            var tally = player.Tiles == 1
                ? Localizer.F(UiText.TallyOneTile, player.Points)
                : Localizer.F(UiText.TallyTiles, player.Tiles, player.Points);
            lines.Add(Localizer.F(UiText.HistoryPlayer, player.Name, tally));
        }

        void Close() => shownGame = null;
        return new PopupContent(
            GameModeInfo.Name(record.Settings.Mode) + " · " + Day(record.Ended),
            string.Join("\n", lines),
            new PanelButton(Localizer.T(UiText.Back), Close))
        {
            Cancel = Close,
        };
    }

    private static string Day(long unixMilliseconds) => UiStrings.Date(Localizer.Language, LocalTime(unixMilliseconds));

    private static string Clock(long unixMilliseconds) => UiStrings.Time(LocalTime(unixMilliseconds));

    private static DateTime LocalTime(long unixMilliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0L, Math.Min(unixMilliseconds, 253_402_300_799_000L))).ToLocalTime().DateTime;
}
