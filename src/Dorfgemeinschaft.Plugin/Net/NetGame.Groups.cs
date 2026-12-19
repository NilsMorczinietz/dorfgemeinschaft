using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Session;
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

    /// <summary>Name of the group test runs found (<see cref="GroupChoice.Founded"/>): a space, umlauts and a tag sign.</summary>
    private const string FoundedTitle = "Wiesen & Wälder <b>";

    private GroupDesk desk = null!;
    private GroupStore store = null!;
    private float groupsSavedAt = -100f;
    private float membersCheckedAt = -100f;
    private int placementsRecorded = -1;
    private int membersSeen = -1;
    private bool startRequested;
    private bool presetApplied;
    private bool groupGameStarted;
    private string offered = string.Empty;
    private GroupPlan? startedPlan;
    private string lobbyProgressShown = string.Empty;

    /// <summary>The group shown in the lobby: the host's choice, or what the host offered (null: a new group).</summary>
    public Group? LobbyGroup => host != null ? desk.Selected : client?.Offer?.Group;

    /// <summary>On the host: the group this table plays with, in the lobby and during the game (null: none yet).</summary>
    public Group? TableGroup => host != null ? desk.Current ?? desk.Selected : null;

    /// <summary>What the next game will be; null on a guest before the host's offer arrived.</summary>
    public GroupPlan? LobbyPlan => host != null ? desk.Plan : client?.Offer?.Plan;

    /// <summary>Host: the start was asked for and waits until every guest's copy is in.</summary>
    public bool WaitingForGroups => host != null && host.State == HostState.Lobby && startRequested;

    /// <summary>The game's state for a new player, for "x of n unlocked".</summary>
    public static GroupProgress NewPlayerProgress => ProgressBridge.Baseline ?? GroupProgress.Empty;

    GroupProgress ILobbyView.Everything => NewPlayerProgress;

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

    /// <summary>Host in the lobby: the next group in line (or a new one).</summary>
    public void ChangeGroup()
    {
        if (host != null && host.State == HostState.Lobby && !startRequested)
        {
            desk.SelectNext(PresentKeys());
        }
    }

    /// <summary>Host in the lobby: a new game although the group has an open one; the open one is dropped.</summary>
    public void StartNewGameInstead()
    {
        if (host != null && host.State == HostState.Lobby && !startRequested)
        {
            desk.NewGameWanted = true;
            StartGame();
        }
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private void OpenGroups(SessionIdentity identity)
    {
        store = new GroupStore(setup.GroupDirectory);
        desk = new GroupDesk(store.LoadAll(), identity.PlayerKey);
        adapter.Starting += OnGameStarting;
        if (client != null)
        {
            client.CopyProvider = offer => desk.CopyFor(offer);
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
                if (group != null)
                {
                    desk.Choose(group);
                }
                else
                {
                    Plugin.Log.LogWarning("Groups: the group chosen in the menu is not there; the lobby suggests one.");
                }
            }
            else if (setup.Group == GroupChoice.New)
            {
                desk.Choose(null);
            }
            else if (setup.Group == GroupChoice.Founded)
            {
                // As from the menu's "+" card: a named group without members, chosen before anyone comes.
                var founded = Group.New(Guid.NewGuid(), Now(), GroupProgress.Empty, FoundedTitle);
                desk.Put(founded);
                desk.Choose(founded);
            }
            else if (setup.Group == GroupChoice.Latest)
            {
                var groups = desk.Groups;
                desk.Choose(groups.Count > 0 ? groups[0] : null);
            }
        }

        if (!startRequested)
        {
            desk.Suggest(PresentKeys());
        }

        while (session.TryTakeCopy(out var copy))
        {
            var taken = desk.TakeCopy(copy.Key, copy.Group);
            Plugin.Log.LogInfo($"Groups: {(taken ? "took in" : "ignored")} the copy of player {copy.Seat + 1} (open game: {copy.Group.Open?.Length.ToString(CultureInfo.InvariantCulture) ?? "none"}).");
        }

        var signature = OfferSignature();
        if (signature != offered)
        {
            offered = signature;
            session.OfferGroup(desk.Plan, desk.Selected);
            Plugin.Log.LogInfo($"Groups: offering {Describe(desk.Selected, desk.Plan)}.");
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
        var begun = desk.BeginAsHost(setup.Seed ?? new System.Random().Next(0, int.MaxValue), PresentMembers(now), now);
        playersAtStart = session.PlayerCount;
        groupGameStarted = true;
        Plugin.Log.LogInfo($"Groups: playing with {Describe(desk.Current, startedPlan.Value)}.");
        session.StartGame(begun.Seed, begun.Start, begun.Restore, begun.RestorePlacers);
        SaveGroups(force: true);
    }

    /// <summary>The adapter sets up a game: a guest's copy follows the host's start.</summary>
    private void OnGameStarting(int seed, GroupStart? start)
    {
        if (client == null || start == null)
        {
            return;
        }

        desk.BeginAsGuest(start, seed, Now());
        groupGameStarted = true;
        startedPlan ??= client.Offer?.Plan ?? (start.MovesToRestore > 0 ? GroupPlan.Continue : GroupPlan.NewGame);
        placementsRecorded = -1;
        membersSeen = -1;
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
            if (present.Any(m => !group.IsMember(m.Key)))
            {
                desk.UpdateMembers(present);
                host.UpdateMembers(desk.Current!.Members);
                Plugin.Log.LogInfo($"Groups: {string.Join(", ", present.Where(m => !group.IsMember(m.Key)).Select(m => m.Name))} joined the group.");
            }
        }
        else if (client?.Start is { } start && start.Group.Members.Count != membersSeen)
        {
            membersSeen = start.Group.Members.Count;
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
            desk.Finished(adapter.Score, reached, Now());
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

    /// <summary>The result lines about the group, for the test scripts.</summary>
    private IEnumerable<string> GroupResultLines()
    {
        var group = desk?.Current;
        var everything = NewPlayerProgress;
        yield return "group: " + (group == null ? "-" : group.Id.ToString("N", CultureInfo.InvariantCulture) + ", " + group.Members.Count.ToString(CultureInfo.InvariantCulture) + " members");
        yield return "group-plan: " + (startedPlan?.ToString().ToLowerInvariant() ?? "-");
        yield return "group-title: " + (group == null || group.Title.Length == 0 ? "-" : group.Title);
        yield return "restored: " + (host?.RestoredMoves ?? client?.Start?.MovesToRestore ?? 0).ToString(CultureInfo.InvariantCulture);
        yield return "restore-skipped: " + RestoreSkipped.ToString(CultureInfo.InvariantCulture);
        yield return "group-open-game: " + (group?.Open == null ? "none" : group.Open.Length.ToString(CultureInfo.InvariantCulture) + " placements");
        yield return "group-games-finished: " + (group?.GamesFinished ?? 0).ToString(CultureInfo.InvariantCulture);
        yield return "group-progress: " + (group == null ? "-" : group.Progress.CompletedFrom(everything).Hash().ToString("x8", CultureInfo.InvariantCulture));
        yield return "group-unlocked: " + (group == null ? "-" : group.Progress.CompletedFrom(everything).UnlockedRewards.ToString(CultureInfo.InvariantCulture)
            + " of " + everything.Rewards.Count.ToString(CultureInfo.InvariantCulture));
    }

    private string OfferSignature()
    {
        var group = desk.Selected;
        return group == null
            ? desk.Plan.ToString()
            : string.Join("|", desk.Plan, group.Id, group.Members.Count, group.Open?.Id, group.Open?.Length, group.Progress.Hash(), group.Closed.Count, group.GamesFinished);
    }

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
        : $"group {group.Id.ToString("N", CultureInfo.InvariantCulture).Substring(0, 8)} ({group.Members.Count} members, {plan.ToString().ToLowerInvariant()}"
            + (plan == GroupPlan.Continue ? $" after {group.Open!.Length} placements)" : ")");
}
