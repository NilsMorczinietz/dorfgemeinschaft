using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Groups;

/// <summary>
/// The groups of one computer and what happens to them around a network game: which group the
/// host plays with, what guests send and take over, and what every player saves while the game
/// runs. No storage and no game: the plugin loads the groups, saves what <see cref="TakeChanged"/>
/// names and reports the game's progress.
/// </summary>
public sealed class GroupDesk
{
    private readonly Dictionary<Guid, Group> groups = new Dictionary<Guid, Group>();
    private readonly HashSet<Guid> changed = new HashSet<Guid>();
    private readonly string ownKey;
    private Guid? selectedId;

    public GroupDesk(IEnumerable<Group> stored, string ownKey)
    {
        this.ownKey = ownKey ?? throw new ArgumentNullException(nameof(ownKey));
        foreach (var group in stored ?? throw new ArgumentNullException(nameof(stored)))
        {
            // Two files of the same group (a copied folder): both count.
            groups[group.Id] = groups.TryGetValue(group.Id, out var known) ? Group.Merge(known, group) : group;
        }
    }

    /// <summary>This player's key (as in <see cref="Group.Host"/> and the member list).</summary>
    public string OwnKey => ownKey;

    /// <summary>Every group of this computer, the most recently played first.</summary>
    public IReadOnlyList<Group> Groups => groups.Values.OrderByDescending(g => g.LastPlayed).ThenBy(g => g.Id).ToList();

    /// <summary>The groups this player may open a table with (<see cref="Group.MayHost"/>), the most recently played first.</summary>
    public IReadOnlyList<Group> Hostable => Groups.Where(g => g.MayHost(ownKey)).ToList();

    /// <summary>Host: the group the next game is played with; null for a new group.</summary>
    public Group? Selected => selectedId.HasValue && groups.TryGetValue(selectedId.Value, out var group) ? group : null;

    /// <summary>Host: true once the player picked a group; from then on the lobby no longer suggests one.</summary>
    public bool ChoseManually { get; private set; }

    /// <summary>Host: the players chose a new game although the group has an open one (which is then dropped).</summary>
    public bool NewGameWanted { get; set; }

    /// <summary>Host: what the next game will be.</summary>
    public GroupPlan Plan =>
        Selected is not { } group ? GroupPlan.NewGroup
        : group.Open is { HasMoves: true } && !NewGameWanted ? GroupPlan.Continue
        : GroupPlan.NewGame;

    /// <summary>The group of the running (or last) game; null before the first.</summary>
    public Group? Current => currentId.HasValue && groups.TryGetValue(currentId.Value, out var group) ? group : null;

    private Guid? currentId;

    public Group? Find(Guid id) => groups.TryGetValue(id, out var group) ? group : null;

    /// <summary>Groups changed since the last call: the ones to save.</summary>
    public IReadOnlyList<Group> TakeChanged()
    {
        var result = changed.Where(groups.ContainsKey).Select(id => groups[id]).ToList();
        changed.Clear();
        return result;
    }

    /// <summary>Host: proposes the group that fits the players present, unless the player chose one.</summary>
    /// <returns>True when the selection changed.</returns>
    public bool Suggest(IReadOnlyCollection<string> present)
    {
        if (ChoseManually)
        {
            return false;
        }

        return Select(GroupChooser.Suggest(Hostable, present, ownKey)?.Id);
    }

    /// <summary>Host: plays with this group (null: a new one) whoever comes.</summary>
    /// <returns>False, choosing nothing, for a group whose host is somebody else: it is opened only at its host's table.</returns>
    public bool Choose(Group? group)
    {
        if (group != null && !group.MayHost(ownKey))
        {
            return false;
        }

        ChoseManually = true;
        Select(group?.Id);
        return true;
    }

    /// <summary>Host: the next choice in line (groups with the most players present first, then a new group).</summary>
    public void SelectNext(IReadOnlyCollection<string> present)
    {
        var order = GroupChooser.Rank(Hostable, present).Select(g => (Guid?)g.Id).Concat(new Guid?[] { null }).ToList();
        var index = order.IndexOf(selectedId);
        ChoseManually = true;
        Select(order[(index + 1) % order.Count]);
    }

    /// <summary>
    /// Host: takes in a guest's copy of the selected group. Only a member's copy counts, by the host's own copy (for a
    /// group from before hosts were noted also by the guest's own one: somebody who played on with others of the group
    /// meanwhile); a player who never played with the group cannot bring anything into it. Even a member's copy brings
    /// only what the games left in it (<see cref="Group.FromGuest"/>): who belongs to the group stays the host's to say.
    /// </summary>
    /// <param name="now">The host's clock (Unix milliseconds): time stamps from further ahead are not taken.</param>
    /// <returns>True when the selected group changed (offer it again).</returns>
    public bool TakeCopy(string? key, Group copy, long now)
    {
        var selected = Selected;
        if (copy == null || selected == null || copy.Id != selected.Id)
        {
            return false;
        }

        var member = selected.IsMember(key) || (selected.Host.Length == 0 && !selected.IsRemoved(key) && copy.IsMember(key));
        if (!member)
        {
            return false;
        }

        var taken = Group.FromGuest(selected, copy, now);
        if (Group.AddsNothing(selected.Summary(), taken))
        {
            return false;
        }

        // The guest's copy cannot make anyone else the host.
        var merged = Group.Merge(selected, taken);
        Put(merged.Host == selected.Host ? merged : merged.WithHost(selected.Host));
        return true;
    }

    /// <summary>
    /// Host: the game begins with the selected group (a new one if none) and these players. Says
    /// with which seed and progress everyone sets up the game and which placements are placed again.
    /// </summary>
    /// <param name="newGames">
    /// The rule for unlocks of a new game (test runs only ask for the old one); a continued game
    /// keeps the rule it was begun with.
    /// </param>
    /// <param name="newSettings">How a new game is played (null: Classic); a continued game keeps its own and only takes over how it is shown.</param>
    /// <param name="heartSteps">Test runs only: the group is at least this far on the path to its hearts.</param>
    public GroupGameStart BeginAsHost(int newSeed, IReadOnlyList<GroupMember> players, long now, UnlockTiming newGames = UnlockTiming.AtOnce, GameSettings? newSettings = null, int heartSteps = 0)
    {
        if (!UnlockTimings.IsDefined(newGames))
        {
            throw new ArgumentOutOfRangeException(nameof(newGames));
        }

        if (Selected is { } chosen && !chosen.MayHost(ownKey))
        {
            throw new InvalidOperationException("Only the group's host opens a table with it.");
        }

        // A new group is this player's; one saved before hosts were noted becomes theirs now.
        var group = (Selected ?? Group.New(Guid.NewGuid(), now, GroupProgress.Empty)).HostedBy(ownKey)
            .WithMembers(players ?? throw new ArgumentNullException(nameof(players))).WithHeartSteps(heartSteps);
        GroupGameStart begun;
        if (Plan == GroupPlan.Continue)
        {
            var open = group.Open!;
            group = group.StartGame(open.Id, open.Seed, open.StartProgress, now, open.Unlocks, newSettings);
            open = group.Open!;
            begun = new GroupGameStart(new GroupStart(group.Summary(), open.Id, open.StartProgress, open.Moves.Count, open.Unlocks), open.Seed, open.Moves, open.Placers, open.Settings, open.Hearts);
        }
        else
        {
            var gameId = Guid.NewGuid();
            var startProgress = group.Progress;
            var settings = newSettings ?? GameSettings.Classic;
            group = group.StartGame(gameId, newSeed, startProgress, now, newGames, settings);
            begun = new GroupGameStart(new GroupStart(group.Summary(), gameId, startProgress, 0, newGames), newSeed, Array.Empty<PlacementRecord>(), null, settings, group.Open!.Hearts);
        }

        Put(group);
        currentId = group.Id;
        selectedId = group.Id;
        NewGameWanted = false;
        return begun;
    }

    /// <summary>
    /// Guest: the own copy of the offered group, if it holds anything the host's lacks; else null. Only for the group's
    /// own host: anybody else who names it (its id is no secret among friends) learns nothing from this player.
    /// </summary>
    /// <param name="hostKey">The key of the table's host, as the connection knows it (null: unknown).</param>
    public Group? CopyFor(GroupOffer offer, string? hostKey)
    {
        var mine = offer?.Group != null ? Find(offer.Group.Id) : null;
        return mine != null && IsTableOf(mine, hostKey) && !Group.AddsNothing(offer!.Group!, mine) ? mine : null;
    }

    /// <summary>
    /// Guest: the host started a game (or this player rebuilds it); the own copy follows the host's. Only the group's own
    /// host is followed: a table that names somebody else's group, or claims another host, changes no copy and saves nothing.
    /// </summary>
    /// <param name="hostKey">The key of the table's host, as the connection knows it (null: unknown).</param>
    /// <param name="settings">How the game is played, from the host's start (null: Classic).</param>
    /// <param name="hearts">The hearts the game begins with, from the host's start.</param>
    /// <returns>False when the copy does not follow this table (the game is played, but nothing of it is saved).</returns>
    public bool BeginAsGuest(GroupStart start, string? hostKey, int seed, long now, GameSettings? settings = null, HeartStock hearts = default)
    {
        if (start == null)
        {
            throw new ArgumentNullException(nameof(start));
        }

        var known = Find(start.Group.Id);
        if (!IsTableOf(start.Group, hostKey) || (known != null && !IsTableOf(known, hostKey)))
        {
            currentId = null;
            return false;
        }

        var group = known != null ? known.TakeOver(start.Group) : start.Group;

        // The host's summary names the open game without its placements; this copy records its own.
        // So does a copy of the game with other hearts than the host says: it is recorded anew.
        if (group.Open != null && (!group.Open.HasMoves || (group.Open.Id == start.GameId && group.Open.Hearts != hearts)))
        {
            group = group.DiscardOpenGame();
        }

        // The host's rule counts, for the own copy too: its placements are played under it. So does the host's moment of
        // the game's beginning (in its summary), so that every copy of the history records the game alike.
        var started = start.Group.Open is { } hosts && hosts.Id == start.GameId ? hosts.Started : (long?)null;
        Put(group.StartGame(start.GameId, seed, start.StartProgress, now, start.Unlocks, settings, started, hearts));
        currentId = group.Id;
        return true;
    }

    /// <summary>True when the table of <paramref name="hostKey"/> may speak for this copy: its own host's, or any for a copy without one.</summary>
    private static bool IsTableOf(Group group, string? hostKey) =>
        group.Host.Length == 0 || (hostKey != null && group.Host == hostKey);

    /// <summary>Somebody new took a seat in the running game.</summary>
    public void UpdateMembers(IEnumerable<GroupMember> members)
    {
        if (Current is { } group)
        {
            var updated = group.WithMembers(members);
            if (!updated.Members.SequenceEqual(group.Members, MemberComparer.Instance))
            {
                Put(updated);
            }
        }
    }

    /// <summary>
    /// Host: takes the right to sit down from a player of this group (<paramref name="removed"/>), or gives it back.
    /// Never the host's own; <paramref name="name"/> names a player who is not a member yet (sitting at the table).
    /// </summary>
    /// <returns>True when the group changed (saved, and shown to the others).</returns>
    public bool ChangeMember(Guid groupId, string key, string name, bool removed, long now)
    {
        if (key == null || key == ownKey || !groups.TryGetValue(groupId, out var group))
        {
            return false;
        }

        var changedGroup = removed ? group.Remove(key, name ?? string.Empty, now) : group.Readmit(key, now);
        if (ReferenceEquals(changedGroup, group))
        {
            return false;
        }

        Put(changedGroup);
        return true;
    }

    /// <summary>A player renamed the group; false when nothing changed (unknown group, empty or the same name).</summary>
    public bool Rename(Guid groupId, string? title, long now)
    {
        if (!groups.TryGetValue(groupId, out var group))
        {
            return false;
        }

        var renamed = group.Rename(title, now);
        if (ReferenceEquals(renamed, group))
        {
            return false;
        }

        Put(renamed);
        return true;
    }

    /// <summary>The game went on: saves its placements, who placed them ("" where unknown) and the progress reached so far.</summary>
    public void Progressed(IReadOnlyList<PlacementRecord> placements, IReadOnlyList<string>? placers, GroupProgress reached, long now)
    {
        if (Current is { Open: not null } group)
        {
            Put(group.RecordMoves(placements, placers, reached, now));
        }
    }

    /// <summary>The landscape is complete: the game is closed and goes into the history, what it unlocked stays.</summary>
    /// <param name="players">Tiles and points per player as the host counted them (null: from the saved placements).</param>
    /// <param name="heartPoints">What the hearts brought on top of <paramref name="score"/>, as the host counted.</param>
    public void Finished(int score, GroupProgress reached, long now, IReadOnlyList<PlayerTally>? players = null, int heartPoints = 0)
    {
        if (Current is { Open: not null } group)
        {
            Put(group.FinishGame(score, reached, now, players, heartPoints));
        }
    }

    /// <summary>A group as it was saved (or as it came from elsewhere): stored and saved.</summary>
    public void Put(Group group)
    {
        groups[(group ?? throw new ArgumentNullException(nameof(group))).Id] = group;
        changed.Add(group.Id);
    }

    private bool Select(Guid? id)
    {
        if (selectedId == id)
        {
            return false;
        }

        selectedId = id;
        NewGameWanted = false;
        return true;
    }

    private sealed class MemberComparer : IEqualityComparer<GroupMember>
    {
        public static readonly MemberComparer Instance = new MemberComparer();

        public bool Equals(GroupMember? x, GroupMember? y) =>
            x != null && x.SameAs(y);

        public int GetHashCode(GroupMember obj) => obj.Key.GetHashCode();
    }
}

/// <summary>How the host starts a group game: what everyone is told, the seed, and the placements to place again.</summary>
public sealed class GroupGameStart
{
    public GroupGameStart(GroupStart start, int seed, IReadOnlyList<PlacementRecord> restore, IReadOnlyList<string>? restorePlacers = null, GameSettings? settings = null, HeartStock hearts = default)
    {
        Start = start ?? throw new ArgumentNullException(nameof(start));
        Seed = seed;
        Settings = settings ?? GameSettings.Classic;
        Restore = restore ?? throw new ArgumentNullException(nameof(restore));
        RestorePlacers = restorePlacers ?? Array.Empty<string>();
        Hearts = hearts;
    }

    public GroupStart Start { get; }

    public int Seed { get; }

    /// <summary>How the game is played: the new game's settings, or those a continued game was begun with.</summary>
    public GameSettings Settings { get; }

    /// <summary>The hearts the game begins (or began) with.</summary>
    public HeartStock Hearts { get; }

    public IReadOnlyList<PlacementRecord> Restore { get; }

    /// <summary>Who placed each of <see cref="Restore"/> ("" or missing where unknown).</summary>
    public IReadOnlyList<string> RestorePlacers { get; }
}
