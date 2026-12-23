using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// The table of a save game, in five pages: the table itself (mode tabs like over the game's own
/// mode pages, who sits at it, what the next game will be, the buttons), the custom rules with the
/// game's sliders, the save game's players (the host removes them), its
/// history and the table's settings. The host chooses, everyone sees the same. Every page leads back with its last button.
/// </summary>
internal sealed partial class SteamLobby
{
    /// <summary>
    /// Games per page of the history: with the summary and one row of buttons, the page ends above the
    /// GitHub button in the screen's corner (16:10 is the tallest the game lays out).
    /// </summary>
    private const int HistoryPerPage = 5;

    /// <summary>Players per page of the players page: with the hint and two rows of buttons, it ends above the GitHub button.</summary>
    private const int MembersPerPage = 4;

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
    private int membersPage;

    /// <summary>The player the host clicked on the players page: removing waits for a yes.</summary>
    private MemberView? memberToChange;

    private enum LobbyPage
    {
        Table,
        Rules,
        History,
        Members,
        Settings,
    }

    /// <summary>The lobby: one of its pages.</summary>
    private void AddLobby(MenuContent content, NetGame net, string title)
    {
        var group = net.LobbyGroup;
        if (lobbyPage == LobbyPage.Rules && net.LobbyPlan != null && net.LobbySettings.Mode == SharedMode.Custom)
        {
            AddRulesPage(content, net);
            return;
        }

        if (lobbyPage == LobbyPage.History && group != null)
        {
            AddHistoryPage(content, net, group);
            return;
        }

        if (lobbyPage == LobbyPage.Members)
        {
            AddMembersPage(content, net);
            return;
        }

        if (lobbyPage == LobbyPage.Settings && net.LobbyPlan != null)
        {
            AddSettingsPage(content, net);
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
        membersPage = 0;
        shownGame = null;
        askNewGame = false;
        memberToChange = null;
        tableNameDraft = null;
    }

    private void AddTable(MenuContent content, NetGame net, string title)
    {
        var settings = net.LobbySettings;
        var known = net.LobbyPlan != null;
        content.Tabs(TableTabs(net));

        // As on the game's own save game pages the title names the mode (it changes with the tabs); the save game's
        // name stands below it, and the host renames it there.
        content.Title(known ? GameModeInfo.Name(settings.Mode) : title);
        if (known)
        {
            content.Text(
                Localizer.F(UiText.GroupName, title),
                MenuTextKind.Body,
                net.CanRenameGroup ? () => tableNameDraft = net.LobbyGroup?.Name(3) ?? string.Empty : null);
        }

        AddSeats(content, net);
        AddRenameDialog(content, net);
        if (net.SelfRemoved)
        {
            // Another player took this one out of the save game (learned from a copy that came in): no game here.
            content.Text(Localizer.T(UiText.SelfRemoved), MenuTextKind.Notice);
            content.Buttons(new PanelButton(Localizer.T(UiText.CloseTable), net.Leave));
            return;
        }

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

    /// <summary>The save game's name being typed at the table; null while nobody renames it.</summary>
    private string? tableNameDraft;

    /// <summary>The host's question for the save game's new name, while it may still be renamed.</summary>
    private void AddRenameDialog(MenuContent content, NetGame net)
    {
        if (tableNameDraft == null)
        {
            return;
        }

        if (!net.CanRenameGroup)
        {
            tableNameDraft = null;
            return;
        }

        void Close() => tableNameDraft = null;
        content.Dialog = new PopupContent(
            Localizer.T(UiText.NewGroupTitle),
            string.Empty,
            new PanelButton(Localizer.T(UiText.RenameGroup), () =>
            {
                net.RenameGroup(tableNameDraft);
                Close();
            }),
            new PanelButton(Localizer.T(UiText.Back), Close))
        {
            Input = new PopupInput(tableNameDraft, Localizer.T(UiText.NewGroupPlaceholder), PlayerName.MaxCharacters, typed => tableNameDraft = typed),
            Cancel = Close,
        };
    }

    /// <summary>
    /// The one tab row of the table and its pages, so it stays put when a page opens: the modes at the left (in the lobby,
    /// once the plan is known), the pages at the right.
    /// </summary>
    private MenuTabs TableTabs(NetGame net) =>
        new(net.InLobby && net.LobbyPlan != null ? ModeTabs(net, net.LobbySettings) : Array.Empty<MenuModeTab>(), PageTabs(net));

    /// <summary>
    /// The tabs: the host picks a mode with them; a chosen custom mode opens its rules again (for everyone). On one of
    /// the table's pages the chosen mode's tab leads back to the table; the others work as at the table.
    /// </summary>
    private MenuModeTab[] ModeTabs(NetGame net, GameSettings settings)
    {
        var choose = net.IsHost && net.CanChooseSettings;
        var onPage = lobbyPage is LobbyPage.Members or LobbyPage.History or LobbyPage.Settings;
        return TableModes.Select(mode =>
        {
            var selected = mode == settings.Mode;
            Action? click = selected && onPage ? ResetLobbyPages
                : choose ? () => { ResetLobbyPages(); ChooseMode(net, mode); }
                : selected && mode == SharedMode.Custom ? () => lobbyPage = LobbyPage.Rules
                : null;
            return new MenuModeTab(mode, GameModeInfo.Name(mode), selected, click);
        }).ToArray();
    }

    /// <summary>Host: a tab was chosen. The custom mode opens its rules, the ones chosen last (or the standard ones).</summary>
    private void ChooseMode(NetGame net, SharedMode mode)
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

    /// <summary>One line on what the next game will be (its mode is the title): the open game that is continued, or the mode in short.</summary>
    private static string ModeLine(NetGame net, GameSettings settings)
    {
        if (net.LobbyPlan == GroupPlan.Continue && net.LobbyGroup?.Open is { } open)
        {
            return Localizer.F(UiText.LobbyOpenGame, open.Length, open.Score);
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
        var line = about.Length > 0 ? char.ToUpper(about[0], CultureInfo.CurrentCulture) + about.Substring(1) : about;
        return GameModeInfo.HasUnlocks(settings.Mode) ? line : line + " " + Localizer.T(UiText.ModeNoUnlocks);
    }

    private void AddHostChoices(MenuContent content, NetGame net, GameSettings settings)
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

        // Then friends and the way out; the save game's players and history are the tabs at the top.
        content.Buttons(
            new PanelButton(Localizer.T(UiText.InviteFriends), Invite, net.PlayerCount < MaxPlayers),
            new PanelButton(Localizer.T(UiText.CloseTable), net.Leave));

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

    private void AddGuestChoices(MenuContent content, NetGame net, GameSettings settings)
    {
        content.Text(Localizer.T(UiText.WaitingForHost));
        var leave = new PanelButton(Localizer.T(UiText.CloseTable), net.Leave);
        if (net.LobbyPlan == null)
        {
            content.Buttons(leave);
            return;
        }

        content.Buttons(settings.Mode == SharedMode.Custom
            ? new[] { new PanelButton(Localizer.T(UiText.ViewRules), () => lobbyPage = LobbyPage.Rules), leave }
            : new[] { leave });
    }

    /// <summary>
    /// The table's pages as tabs at the right of the tab row: the save game's players, its history and the settings; the
    /// open page's tab is outlined and leads back to the table.
    /// </summary>
    private MenuPageTab[] PageTabs(NetGame net)
    {
        var group = net.LobbyGroup;
        var hasHistory = group != null && (group.History.Count > 0 || group.GamesFinished > 0);
        Action Open(LobbyPage page) => () =>
        {
            lobbyPage = lobbyPage == page ? LobbyPage.Table : page;
            membersPage = 0;
            historyPage = 0;
            shownGame = null;
            memberToChange = null;
        };

        return new[]
        {
            new MenuPageTab(
                MenuPage.Members,
                Localizer.T(UiText.Members),
                lobbyPage == LobbyPage.Members,
                group != null || net.Members.Count > 1 ? Open(LobbyPage.Members) : null),
            new MenuPageTab(
                MenuPage.History,
                Localizer.T(UiText.History),
                lobbyPage == LobbyPage.History,
                hasHistory ? Open(LobbyPage.History) : null),
            new MenuPageTab(
                MenuPage.Settings,
                Localizer.T(UiText.TableSettings),
                lobbyPage == LobbyPage.Settings,
                !net.InLobby || net.LobbyPlan != null ? Open(LobbyPage.Settings) : null),
        };
    }

    /// <summary>
    /// Everyone of the save game, as rows like the seats: who sits at the table, who is away (pale). The host clicks a
    /// row to remove a player; the question names what happens. Removed players are no longer listed.
    /// </summary>
    private void AddMembersPage(MenuContent content, NetGame net)
    {
        var manage = net.IsHost && net.CanManageMembers;
        content.Tabs(TableTabs(net));
        content.Title(Localizer.T(UiText.Members));
        content.Text(Localizer.T(manage ? UiText.MembersHint : UiText.MembersHintGuest));

        var members = net.Members;
        var pages = Math.Max(1, (members.Count + MembersPerPage - 1) / MembersPerPage);
        membersPage = Math.Max(0, Math.Min(membersPage, pages - 1));
        foreach (var member in members.Skip(membersPage * MembersPerPage).Take(MembersPerPage))
        {
            var shown = member;
            var status = member.State switch
            {
                MemberState.AtTable when member.IsNew => Localizer.T(UiText.SeatNew),
                MemberState.AtTable => Localizer.T(UiText.MemberAtTable),
                _ => string.Empty,
            };
            var clickable = manage && !member.IsLocal && !member.IsHost && member.Key.Length > 0;
            content.Seat(new MenuSeat(
                member.IsHost ? 0 : -1,
                member.IsLocal ? member.Name + " (" + Localizer.T(UiText.You) + ")" : member.Name,
                status,
                member.IsLocal,
                present: member.State == MemberState.AtTable,
                clickable ? () => memberToChange = shown : null));
        }

        if (pages > 1)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.PagePrevious), () => membersPage--, membersPage > 0),
                new PanelButton(Localizer.T(UiText.PageNext), () => membersPage++, membersPage < pages - 1));
        }

        // Back to the table goes through the tabs (the open page's tab or a mode), so no back button here.
        if (net.IsHost)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.InviteFriends), Invite, net.PlayerCount < MaxPlayers));
        }

        // The question for the clicked player, while it still applies.
        if (memberToChange is { } asked && manage && members.Any(m => m.Key == asked.Key && m.State == asked.State))
        {
            void Close() => memberToChange = null;
            content.Dialog = new PopupContent(
                Localizer.F(UiText.RemoveMemberQuestion, asked.Name),
                Localizer.F(UiText.RemoveMemberText, asked.Name),
                new PanelButton(Localizer.T(UiText.Back), Close),
                new PanelButton(Localizer.T(UiText.RemoveMember), () =>
                {
                    Close();
                    net.RemoveMember(asked.Key);
                }))
            {
                Cancel = Close,
            };
        }
        else
        {
            memberToChange = null;
        }
    }

    /// <summary>
    /// What the host switches on or off for everyone at the table, named so that it needs no explanation. Guests see
    /// the host's choice; during a game it stays as it began. A further setting is one more switch here. Below them the
    /// save game's path to its hearts, as a picture only.
    /// </summary>
    private void AddSettingsPage(MenuContent content, NetGame net)
    {
        var settings = net.TableSettings;
        content.Tabs(TableTabs(net));
        content.Title(Localizer.T(UiText.TableSettings));
        content.Text(Localizer.T(!net.IsHost ? UiText.SettingsHintGuest : net.InLobby ? UiText.SettingsHint : UiText.SettingsHintPlaying));

        content.Toggle(new MenuToggle(Localizer.T(UiText.HideStack), settings.HidesStack, net.CanChooseDisplay ? net.ChooseHiddenStack : null));
        content.Toggle(new MenuToggle(
            Localizer.T(UiText.Hearts),
            settings.UsesHearts,
            net.CanChooseSettings ? on => net.ChooseSettings(net.LobbySettings.WithHearts(on)) : null));

        // Only the open game needs a word: its hearts are locked although the host chooses.
        if (net.InLobby && net.LobbyPlan == GroupPlan.Continue)
        {
            content.Text(Localizer.T(UiText.HeartsOpenGame));
        }

        content.Heading(Localizer.T(UiText.HeartPathTitle));
        content.HeartPath(new MenuHeartPath(net.LobbyGroup?.HeartSteps ?? 0));
    }

    private void AddRulesPage(MenuContent content, NetGame net)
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
                new PanelButton(Localizer.T(UiText.RulesStandard), () => net.ChooseSettings(net.LobbySettings.WithDefaultRules()), !settings.HasDefaultRules),
                new PanelButton(Localizer.T(UiText.RulesRandom), () => net.ChooseSettings(RandomRules(net.LobbySettings))),
                done);
        }
        else
        {
            content.Buttons(done);
        }
    }

    /// <summary>Host: one rule moved; ignored when it no longer applies (the mode changed meanwhile).</summary>
    private static void ChangeRule(NetGame net, CustomRule rule, int level)
    {
        var current = net.LobbySettings;
        if (current.Mode == SharedMode.Custom && level >= SettingsCatalog.MinRuleLevel && level <= SettingsCatalog.MaxRuleLevel)
        {
            net.ChooseSettings(current.WithRule(rule, level));
        }
    }

    /// <summary>Every rule at a random level, like the game's "Randomize".</summary>
    private static GameSettings RandomRules(GameSettings current) =>
        SettingsCatalog.Rules.Aggregate(
            current,
            (settings, rule) => settings.WithRule(rule, RuleDice.Next(SettingsCatalog.MinRuleLevel, SettingsCatalog.MaxRuleLevel + 1)));

    private void AddHistoryPage(MenuContent content, NetGame net, Group group)
    {
        var everything = NetGame.NewPlayerProgress;
        var history = group.History;
        content.Tabs(TableTabs(net));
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
                finished ? Localizer.F(UiText.HistoryRowFinished, record.Total, record.Tiles) : Localizer.F(UiText.HistoryRowAbandoned, record.Score),
                faded: !finished,
                () => shownGame = shown));
        }

        // One row of buttons, so the page stays clear of the GitHub button: turning pages, then the group's
        // rewards. Back to the table goes through the tabs, so no back button here.
        var buttons = new List<PanelButton>();
        if (pages > 1)
        {
            buttons.Add(new PanelButton(Localizer.T(UiText.HistoryNewer), () => historyPage--, historyPage > 0));
            buttons.Add(new PanelButton(Localizer.T(UiText.HistoryOlder), () => historyPage++, historyPage < pages - 1));
        }

        if (!menu.GaveUp)
        {
            buttons.Add(new PanelButton(Localizer.T(UiText.ShowUnlocks), () => menu.OpenRewards()));
        }

        if (buttons.Count > 0)
        {
            content.Buttons(buttons.ToArray());
        }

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
            Localizer.F(UiText.HistoryResult, record.Total, record.Tiles, record.Unlocked),
        };
        if (record.HeartPoints > 0)
        {
            lines.Add(Localizer.F(UiText.HistoryHearts, record.HeartPoints));
        }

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
