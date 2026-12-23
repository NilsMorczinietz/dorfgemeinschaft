using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// The group side of a network game: in the lobby the host picks the group (suggested from who is
/// there, or chosen), guests send what their copy adds; during the game every player saves the
/// placements and the progress reached; at the end the game is closed or kept for next time.
/// </summary>
internal sealed partial class NetGame
{
    /// <summary>Group files are written at most this often while a game runs (and always at its end).</summary>
    private const float GroupSaveSeconds = 2f;

    /// <summary>How often the host checks whether somebody new sits at the table.</summary>
    private const float MemberCheckSeconds = 1f;

    /// <summary>The lobby's settings go to the guests at most this often.</summary>
    private const float SettingsShowSeconds = 0.2f;

    /// <summary>Name of the group test runs found (<see cref="GroupChoice.Founded"/>): a space, umlauts and a tag sign.</summary>
    private const string FoundedTitle = "Wiesen & Wälder <b>";

    private GroupDesk desk = null!;
    private GroupStore store = null!;
    private float groupsSavedAt = -100f;
    private float membersCheckedAt = -100f;
    private float settingsShownAt = -100f;
    private int placementsRecorded = -1;
    private string membersSeen = string.Empty;

    /// <summary>This player's key, as the groups name it.</summary>
    private string ownKey = string.Empty;
    private bool startRequested;
    private bool presetApplied;
    private bool groupGameStarted;
    private string offered = string.Empty;
    private GroupPlan? startedPlan;

    /// <summary>The rule for the unlocks of the group game being played; null before it begins.</summary>
    private UnlockTiming? startedUnlocks;
    private string lobbyProgressShown = string.Empty;

    /// <summary>Host: the settings chosen in the lobby for a new game; null while the host has not chosen (the group's last ones apply).</summary>
    private GameSettings? chosenSettings;

    /// <summary>Host: the last Custom rules chosen, kept while another mode is tried.</summary>
    private GameSettings? rememberedRules;

    /// <summary>The group shown in the lobby: the host's choice, or what the host offered (null: a new group).</summary>
    public Group? LobbyGroup => host != null ? desk.Selected : client?.Offer?.Group;

    /// <summary>On the host: the group this table plays with, in the lobby and during the game (null: none yet).</summary>
    public Group? TableGroup => host != null ? desk.Current ?? desk.Selected : null;

    /// <summary>What the next game will be; null on a guest before the host's offer arrived.</summary>
    public GroupPlan? LobbyPlan => host != null ? desk.Plan : client?.Offer?.Plan;

    /// <summary>Host: the start was asked for and waits until every guest's copy is in.</summary>
    public bool WaitingForGroups => host != null && host.State == HostState.Lobby && startRequested;

    /// <summary>
    /// How the next game is played, as everyone sees it in the lobby: the open game's settings when
    /// it is continued (shown as the host chose meanwhile), else the host's choice (by default how the group played last). A guest
    /// shows what the host sent; Classic until then.
    /// </summary>
    public GameSettings LobbySettings
    {
        get
        {
            if (host == null)
            {
                return client?.LobbySettings
                    ?? (client?.Offer is { Plan: GroupPlan.Continue, Group.Open: { } shown } ? shown.Settings : GameSettings.Classic);
            }

            if (desk.Plan == GroupPlan.Continue && desk.Selected?.Open is { } open)
            {
                return chosenSettings != null ? open.Settings.WithDisplayOf(chosenSettings) : open.Settings;
            }

            return chosenSettings ?? UsualSettings(desk.Selected);
        }
    }

    /// <summary>Host in the lobby before the start: the settings may be changed (not for a game that is continued).</summary>
    public bool CanChooseSettings => host != null && host.State == HostState.Lobby && !startRequested && desk.Plan != GroupPlan.Continue;

    /// <summary>
    /// Host in the lobby before the start: what only changes how the game is shown may be chosen, for a game that is
    /// continued too (<see cref="GameSettings.WithDisplayOf"/>).
    /// </summary>
    public bool CanChooseDisplay => host != null && host.State == HostState.Lobby && !startRequested;

    /// <summary>How this table plays: in the lobby the next game, then the running one.</summary>
    public GameSettings TableSettings => InLobby ? LobbySettings : host?.Settings ?? client?.Settings ?? GameSettings.Classic;

    /// <summary>
    /// The next tiles of the stack lie face down: in every shared game unless the host chose otherwise. Until a game
    /// has begun they stay hidden too. False outside shared games.
    /// </summary>
    public static bool HidesStack => Active is { } game && (game.host?.Settings ?? game.client?.Settings ?? GameSettings.Classic).HidesStack;

    /// <summary>The Custom rules the host would get back when switching to Custom again.</summary>
    public GameSettings? RememberedRules => rememberedRules;

    /// <summary>Host in the lobby: how the next game is played.</summary>
    public void ChooseSettings(GameSettings settings)
    {
        if (settings == null || !CanChooseSettings)
        {
            return;
        }

        chosenSettings = settings;
        if (settings.Mode == SharedMode.Custom)
        {
            rememberedRules = settings;
        }
    }

    /// <summary>Host in the lobby: the stack is hidden or shown in the next game, or from now on in the continued one.</summary>
    public void ChooseHiddenStack(bool hidden)
    {
        if (CanChooseDisplay)
        {
            chosenSettings = LobbySettings.WithHiddenStack(hidden);
        }
    }

    /// <summary>Host in the lobby: the group's open game is not continued; a new game is set up instead (dropped only when it starts).</summary>
    public void PlanNewGame()
    {
        if (host != null && host.State == HostState.Lobby && !startRequested && desk.Plan == GroupPlan.Continue)
        {
            desk.NewGameWanted = true;
        }
    }

    /// <summary>Host in the lobby: back to continuing the group's open game.</summary>
    public void KeepOpenGame()
    {
        if (host != null && host.State == HostState.Lobby && !startRequested && desk.NewGameWanted)
        {
            desk.NewGameWanted = false;
        }
    }

    /// <summary>True while the host has chosen a new game although the group has an open one.</summary>
    public bool OpenGameSetAside => host != null && desk.NewGameWanted && desk.Selected?.Open is { Length: > 0 };

    /// <summary>
    /// How a group usually plays: test runs as told, else the group's most recent game (the open
    /// one, else the last in its history), else Classic.
    /// </summary>
    private GameSettings UsualSettings(Group? group)
    {
        if (setup.Bot)
        {
            return setup.Settings;
        }

        return group?.Open?.Settings ?? (group != null && group.History.Count > 0 ? group.History[group.History.Count - 1].Settings : null) ?? GameSettings.Classic;
    }

    /// <summary>The game's state for a new player, for "x of n unlocked".</summary>
    public static GroupProgress NewPlayerProgress => ProgressBridge.Baseline ?? GroupProgress.Empty;

    /// <summary>Saved placements placed again so far and in all, while a continued game is being restored.</summary>
    public (int Done, int Total)? Restoring
    {
        get
        {
            if (host != null)
            {
                return host.IsRestoring && host.Start != null ? (host.RestoredMoves, host.Start.MovesToRestore) : null;
            }

            var start = client?.Start;
            return client != null && start != null && client.State == ClientState.Playing && client.PlacementsApplied < start.MovesToRestore
                ? (client.PlacementsApplied, start.MovesToRestore)
                : null;
        }
    }

    /// <summary>Saved placements that could not be placed the same way again (the host knows).</summary>
    public int RestoreSkipped => host?.RestoreSkipped ?? 0;

    /// <summary>Host: whether the player with this key sits at the table.</summary>
    public bool HasSeat(string key) => host?.SeatOf(key) != null;

    /// <summary>Names of the players at the table who are not yet members of the lobby's group.</summary>
    public IReadOnlyList<string> Newcomers
    {
        get
        {
            var group = LobbyGroup;
            if (group == null || host == null)
            {
                return Array.Empty<string>();
            }

            return Seats.Where(s => s.Present && !group.IsMember(host.KeyOf(s.Index))).Select(s => s.Name).ToList();
        }
    }

    /// <summary>The save game whose players the screen lists: the table's on the host, what the host sent on a guest.</summary>
    private Group? MembersGroup => host != null
        ? (InLobby ? desk.Selected : desk.Current ?? desk.Selected)
        : InLobby ? client?.Offer?.Group : desk.Current ?? client?.Offer?.Group;

    /// <summary>
    /// The players of the table's save game as the screen lists them: who sits at the table (newcomers included), who
    /// is away; removed players are not listed.
    /// </summary>
    public IReadOnlyList<MemberView> Members => MemberView.List(MembersGroup, Seats, LocalPlayer, seat => host?.KeyOf(seat), ownKey);

    /// <summary>Host: may take players out of the save game (not while the game is being set up).</summary>
    public bool CanManageMembers => host != null && !finished && MembersGroup != null && (InLobby || IsPlaying) && !startRequested;

    /// <summary>Host: the save game says the host was removed from it (by another player, in a copy taken in): no game can start.</summary>
    public bool SelfRemoved => host != null && MembersGroup is { } group && group.IsRemoved(ownKey);

    /// <summary>Host: takes this player's right to sit down; whoever sits at the table with it is sent away at once.</summary>
    public void RemoveMember(string key)
    {
        var group = MembersGroup;
        if (!CanManageMembers || group == null || string.IsNullOrEmpty(key) || key == ownKey)
        {
            return;
        }

        var seat = host!.SeatOf(key);
        var name = seat is { } index ? Seats.FirstOrDefault(s => s.Index == index).Name : group.Members.FirstOrDefault(m => m.Key == key)?.Name ?? string.Empty;
        if (!desk.ChangeMember(group.Id, key, name ?? string.Empty, removed: true, Now()))
        {
            return;
        }

        Plugin.Log.LogInfo($"Groups: removed: {name}.");
        if (seat is { } sent)
        {
            host.SendAway(sent);
        }

        // In a running game the others learn it right away (the lobby offers the changed group anyway).
        if (!InLobby && desk.Current is { } current && current.Id == group.Id)
        {
            host.UpdateMembers(current.Members);
        }

        SaveGroups(force: true);
    }

    /// <summary>Host in the lobby: may rename the table's save game (the guests see it with the next offer).</summary>
    public bool CanRenameGroup => host != null && !finished && InLobby && !startRequested && desk.Selected != null && !SelfRemoved;

    /// <summary>Host: renames the table's save game; every copy takes the newer name when the next game starts.</summary>
    public void RenameGroup(string? title)
    {
        if (!CanRenameGroup || desk.Selected is not { } group || !desk.Rename(group.Id, title, Now()))
        {
            return;
        }

        Plugin.Log.LogInfo("Groups: renamed the save game.");
        SaveGroups(force: true);
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private void OpenGroups(SessionIdentity identity)
    {
        store = new GroupStore(setup.GroupDirectory);
        ownKey = identity.PlayerKey;
        desk = new GroupDesk(store.LoadAll(), identity.PlayerKey);
        adapter.Starting += OnGameStarting;
        if (client != null)
        {
            client.CopyProvider = offer => desk.CopyFor(offer, client.HostKey);
        }
    }

    /// <summary>Host, every frame in the lobby: the group to play with, the guests' copies, the offer, the start.</summary>
    private void UpdateGroupLobby(HostSession session)
    {
        if (!presetApplied)
        {
            presetApplied = true;
            if (setup.GroupId is { } chosen)
            {
                var group = desk.Find(chosen);
                if (group == null)
                {
                    Plugin.Log.LogWarning("Groups: the group chosen in the menu is not there; the lobby suggests one.");
                }
                else if (!desk.Choose(group))
                {
                    // The menu offers only the player's own; a game goes out from its host only.
                    Plugin.Log.LogWarning("Groups: the group chosen in the menu is somebody else's to open; the lobby suggests one of this player's.");
                }
            }
            else if (setup.Group == GroupChoice.New)
            {
                desk.Choose(null);
            }
            else if (setup.Group == GroupChoice.Founded)
            {
                // As from the menu's "+" card: a named group without members, chosen before anyone comes.
                var founded = Group.New(Guid.NewGuid(), Now(), GroupProgress.Empty, FoundedTitle, ownKey);
                desk.Put(founded);
                desk.Choose(founded);
            }
            else if (setup.Group == GroupChoice.Latest)
            {
                // The most recent one this player may open: somebody else's goes on only at its host's table.
                var groups = desk.Hostable;
                desk.Choose(groups.Count > 0 ? groups[0] : null);
            }
        }

        if (!startRequested)
        {
            desk.Suggest(PresentKeys());
        }

        while (session.TryTakeCopy(out var copy))
        {
            var taken = desk.TakeCopy(copy.Key, copy.Group, Now());
            Plugin.Log.LogInfo($"Groups: {(taken ? "took in" : "ignored")} the copy of player {copy.Seat + 1} (open game: {copy.Group.Open?.Length.ToString(CultureInfo.InvariantCulture) ?? "none"}).");
        }

        var signature = OfferSignature();
        if (signature != offered)
        {
            offered = signature;
            session.OfferGroup(desk.Plan, desk.Selected);
            Plugin.Log.LogInfo($"Groups: offering {Describe(desk.Selected, desk.Plan)}.");
        }

        // Everyone sees how the next game will be played: sent when it changes, at most five times a second
        // (a slider dragged back and forth); the start carries the final choice anyway.
        var settings = LobbySettings;
        if (!settings.Equals(session.LobbySettings) && Time.realtimeSinceStartup - settingsShownAt >= SettingsShowSeconds)
        {
            settingsShownAt = Time.realtimeSinceStartup;
            session.ShowSettings(settings);
            Plugin.Log.LogInfo($"Lobby: the next game is {settings.Describe()}.");
        }

        if (startRequested && SelfRemoved)
        {
            startRequested = false;
        }

        if (startRequested && CanStartGame && session.GroupsSettled)
        {
            BeginHostGame(session);
        }
    }

    /// <summary>
    /// In the lobby the game's own rewards screen shows what the group has: the chosen group's
    /// progress (the new-player state for a new group) is set up in the game, as every game of the
    /// group starts from it anyway. Only the multiplayer profile is touched, and nothing is counted.
    /// </summary>
    private void ShowLobbyProgress()
    {
        if (finished || !InLobby || LobbyPlan == null)
        {
            return;
        }

        var group = LobbyGroup;
        var progress = group?.Progress ?? GroupProgress.Empty;
        var signature = (group?.Id.ToString("N", CultureInfo.InvariantCulture) ?? "new") + ":" + progress.Hash().ToString(CultureInfo.InvariantCulture);
        if (signature == lobbyProgressShown)
        {
            return;
        }

        lobbyProgressShown = signature;
        var problem = ProgressBridge.Apply(progress);
        if (problem != null)
        {
            Plugin.Log.LogWarning($"Groups: the rewards screen keeps what it showed: {problem}.");
            return;
        }

        ProgressBridge.RefreshRewardsScreen();
        Plugin.Log.LogInfo($"Groups: the rewards screen shows {(group == null ? "the new-player state (new group)" : "the group's unlocks")}.");
    }

    private void BeginHostGame(HostSession session)
    {
        startRequested = false;
        var now = Now();
        startedPlan = desk.Plan;

        // Never -1: that is the game's marker for "no fixed seed".
        var begun = desk.BeginAsHost(setup.Seed ?? new System.Random().Next(0, int.MaxValue), PresentMembers(now), now, setup.Unlocks, LobbySettings, setup.HeartSteps);
        playersAtStart = session.PlayerCount;
        groupGameStarted = true;
        startedUnlocks = begun.Start.Unlocks;
        Plugin.Log.LogInfo($"Groups: playing with {Describe(desk.Current, startedPlan.Value)}; unlocks {UnlockRule(begun.Start.Unlocks)}.");
        session.StartGame(begun.Seed, begun.Settings, begun.Start, begun.Restore, begun.RestorePlacers, begun.Hearts);
        SaveGroups(force: true);
    }

    /// <summary>The adapter sets up a game: a guest's copy follows the host's start.</summary>
    private void OnGameStarting(int seed, GameSettings settings, GroupStart? start)
    {
        if (client == null || start == null)
        {
            return;
        }

        if (!desk.BeginAsGuest(start, client.HostKey, seed, Now(), settings, client.Hearts.Stock))
        {
            // Somebody else's save game, or a table that claims another host: played, but no copy changes.
            Plugin.Log.LogWarning("Groups: the table's save game belongs to another host; this game is not saved here.");
            groupGameStarted = false;
            return;
        }

        groupGameStarted = true;
        startedUnlocks = start.Unlocks;
        startedPlan ??= client.Offer?.Plan ?? (start.MovesToRestore > 0 ? GroupPlan.Continue : GroupPlan.NewGame);
        placementsRecorded = -1;
        membersSeen = string.Empty;
        SaveGroups(force: true);
    }

    /// <summary>Every frame while the game runs: the placements and progress so far, and who belongs to the group.</summary>
    private void TrackGroupGame()
    {
        if (!groupGameStarted || desk.Current == null || !IsPlaying)
        {
            return;
        }

        var placements = host?.Placements ?? client!.Placements;
        if (placements.Count != placementsRecorded)
        {
            var reached = ProgressBridge.Capture();
            if (reached != null)
            {
                desk.Progressed(placements, Placers, reached, Now());
                placementsRecorded = placements.Count;
            }
        }

        var realtime = Time.realtimeSinceStartup;
        if (host != null && realtime - membersCheckedAt >= MemberCheckSeconds)
        {
            membersCheckedAt = realtime;
            var present = PresentMembers(Now());
            var group = desk.Current;
            var newcomers = present.Where(m => !group.IsMember(m.Key) && !group.IsRemoved(m.Key)).ToList();
            if (newcomers.Count > 0)
            {
                desk.UpdateMembers(newcomers);
                host.UpdateMembers(desk.Current!.Members);
                Plugin.Log.LogInfo($"Groups: {string.Join(", ", newcomers.Select(m => m.Name))} joined the group.");
            }
        }
        else if (client?.Start is { } start && MembersSignature(start.Group) != membersSeen)
        {
            // New players, and players a host removed or let in again.
            membersSeen = MembersSignature(start.Group);
            desk.UpdateMembers(start.Group.Members);
        }

        SaveGroups(force: false);
    }

    /// <summary>The game ends here: finished games are closed, others stay open for the group's next evening.</summary>
    private GameOutcome FinishGroupGame(GameOutcome outcome)
    {
        RotationCount.BySession = false;
        if (!groupGameStarted || desk.Current is not { Open: not null })
        {
            SandboxState.FreezeProgress();
            return outcome;
        }

        groupGameStarted = false;
        IReadOnlyList<Dorfgemeinschaft.Recording.PlacementRecord> placements =
            host?.Placements ?? client?.Placements ?? (IReadOnlyList<Dorfgemeinschaft.Recording.PlacementRecord>)Array.Empty<Dorfgemeinschaft.Recording.PlacementRecord>();
        var reached = ProgressBridge.Capture() ?? GroupProgress.Empty;
        SandboxState.FreezeProgress();
        if (adapter.IsGameOver)
        {
            // Every placement first, then the end: the history counts them all, the players as the host counted them.
            // The host's moment of the end for everyone, so that each copy of the history records the game alike.
            var ended = host is { Ended: > 0 } ? host.Ended : client is { FinalEnded: > 0 } ? client.FinalEnded : Now();
            desk.Progressed(placements, Placers, reached, Now());
            var stepsBefore = desk.Current?.HeartSteps ?? 0;
            desk.Finished(adapter.Score, reached, ended, host?.Tally ?? (client?.FinalTally is { Count: > 0 } tally ? tally : null), host?.HeartPoints ?? client?.HeartPoints ?? 0);
            if (desk.Current is { } further)
            {
                outcome = outcome.WithHeartSteps(stepsBefore, further.HeartSteps);
            }
        }
        else
        {
            desk.Progressed(placements, Placers, reached, Now());
        }

        // The board as it was left, for the group's card in the menu.
        if (desk.Current is { } played && placements.Count > 0)
        {
            adapter.WithCameraOverBoard(() => GroupPictures.Capture(store, played.Id));
        }

        SaveGroups(force: true);
        return !adapter.IsGameOver && desk.Current?.Open is { Length: > 0 } ? outcome.WithSavedGame() : outcome;
    }

    /// <summary>Who placed each placement of the current game, as far as this computer knows.</summary>
    private IReadOnlyList<string> Placers => host?.Placers ?? client?.Placers ?? (IReadOnlyList<string>)Array.Empty<string>();

    private void SaveGroups(bool force)
    {
        var now = Time.realtimeSinceStartup;
        if (!force && now - groupsSavedAt < GroupSaveSeconds)
        {
            return;
        }

        groupsSavedAt = now;
        foreach (var group in desk.TakeChanged())
        {
            if (!store.Save(group))
            {
                // Tried again with the next save.
                desk.Put(group);
            }
        }
    }

    private static string UnlockRule(UnlockTiming unlocks) => unlocks == UnlockTiming.NextGame ? "next-game" : "at-once";

    /// <summary>The result lines about the group, for the test scripts.</summary>
    private IEnumerable<string> GroupResultLines()
    {
        var group = desk?.Current;
        var everything = NewPlayerProgress;
        yield return "group: " + (group == null ? "-" : group.Id.ToString("N", CultureInfo.InvariantCulture) + ", " + group.ActiveMembers.Count.ToString(CultureInfo.InvariantCulture) + " members");
        yield return "group-plan: " + (startedPlan?.ToString().ToLowerInvariant() ?? "-");
        yield return "group-title: " + (group == null || group.Title.Length == 0 ? "-" : group.Title);
        yield return "group-host: " + (group == null || group.Host.Length == 0 ? "-"
            : group.Members.FirstOrDefault(m => m.Key == group.Host)?.Name ?? group.Host);
        yield return "restored: " + (host?.RestoredMoves ?? client?.Start?.MovesToRestore ?? 0).ToString(CultureInfo.InvariantCulture);
        yield return "restore-skipped: " + RestoreSkipped.ToString(CultureInfo.InvariantCulture);
        yield return "unlock-timing: " + (startedUnlocks is { } unlocks ? UnlockRule(unlocks) : "-");
        yield return "group-open-game: " + (group?.Open == null ? "none" : group.Open.Length.ToString(CultureInfo.InvariantCulture) + " placements");
        yield return "group-games-finished: " + (group?.GamesFinished ?? 0).ToString(CultureInfo.InvariantCulture);
        yield return "group-progress: " + (group == null ? "-" : group.Progress.CompletedFrom(everything).Hash().ToString("x8", CultureInfo.InvariantCulture));
        yield return "group-removed: " + (group == null || !group.Members.Any(m => m.Removed) ? "-"
            : string.Join(", ", group.Members.Where(m => m.Removed).Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal)));
        yield return "group-unlocked: " + (group == null ? "-" : group.Progress.CompletedFrom(everything).UnlockedRewards.ToString(CultureInfo.InvariantCulture)
            + " of " + everything.Rewards.Count.ToString(CultureInfo.InvariantCulture));
        yield return "group-heart-steps: " + (group == null ? "-" : group.HeartSteps.ToString(CultureInfo.InvariantCulture) + ", next game with " + HeartPath.StockAt(group.HeartSteps));
        yield return "game-settings: " + (host?.Settings ?? client?.Settings ?? GameSettings.Classic).Describe();
        yield return "group-history: " + (group?.History.Count ?? 0).ToString(CultureInfo.InvariantCulture) + " games, "
            + (group == null ? "-" : GameHistory.Hash(group.History).ToString("x8", CultureInfo.InvariantCulture));
        var last = group != null && group.History.Count > 0 ? group.History[group.History.Count - 1] : null;
        yield return "group-history-last: " + (last == null ? "-" : string.Join(
            " ",
            last.Ending.ToString().ToLowerInvariant(),
            last.Settings.Describe().Replace(' ', ':'),
            last.Score.ToString(CultureInfo.InvariantCulture) + " points",
            last.HeartPoints.ToString(CultureInfo.InvariantCulture) + " by hearts",
            last.Tiles.ToString(CultureInfo.InvariantCulture) + " tiles",
            last.Unlocked.ToString(CultureInfo.InvariantCulture) + " unlocked",
            last.Players.Count.ToString(CultureInfo.InvariantCulture) + " players"));
    }

    private string OfferSignature()
    {
        var group = desk.Selected;
        return group == null
            ? desk.Plan.ToString()
            : string.Join("|", desk.Plan, group.Id, MembersSignature(group), group.Open?.Id, group.Open?.Length, group.Progress.Hash(), group.Closed.Count, group.GamesFinished,
                GameHistory.Hash(group.History), group.Title, group.TitleChanged, group.HeartSteps);
    }

    private static string MembersSignature(Group group) =>
        string.Join(",", group.Members.Select(m => m.Key + (m.Removed ? "-" : "+") + m.Revision.ToString(CultureInfo.InvariantCulture)));

    private List<string> PresentKeys() =>
        Seats.Where(s => s.Present).Select(s => host?.KeyOf(s.Index)).Where(k => k != null).Select(k => k!).ToList();

    private List<GroupMember> PresentMembers(long now)
    {
        var members = new List<GroupMember>();
        foreach (var seat in Seats)
        {
            var key = seat.Present ? host?.KeyOf(seat.Index) : null;
            if (key != null && Group.IsPlayerKey(key))
            {
                members.Add(new GroupMember(key, seat.Name, now));
            }
        }

        return members;
    }

    private static string Describe(Group? group, GroupPlan plan) => group == null
        ? "a new group"
        : $"group {group.Id.ToString("N", CultureInfo.InvariantCulture).Substring(0, 8)} ({group.ActiveMembers.Count} members, {plan.ToString().ToLowerInvariant()}"
            + (plan == GroupPlan.Continue ? $" after {group.Open!.Length} placements)" : ")");
}
