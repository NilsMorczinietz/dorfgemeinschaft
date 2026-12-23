using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Groups;

/// <summary>
/// Somebody who belongs to a save game (a group): who has sat at its table and may sit down again
/// whenever it is open, or (<see cref="Removed"/>) who a host has taken that right from.
/// </summary>
public sealed class GroupMember
{
    /// <param name="removed">A host took the right to join from this player; only a host lets them in again.</param>
    /// <param name="revision">Counts the changes of <paramref name="removed"/>: of two copies the higher one counts.</param>
    public GroupMember(string key, string name, long lastPlayed, bool removed = false, int revision = 0)
    {
        if (!Group.IsPlayerKey(key) || lastPlayed < 0 || revision < 0)
        {
            throw new ArgumentException("Invalid member.", nameof(key));
        }

        Key = key;
        Name = PlayerName.Sanitize(name);
        LastPlayed = lastPlayed;
        Removed = removed;
        Revision = revision;
    }

    /// <summary>Who the player is: <c>steam:</c> and the Steam ID (from the transport, not claimed by the player), or <c>name:</c> and the name in development games.</summary>
    public string Key { get; }

    public string Name { get; }

    /// <summary>Last game with the group, in seconds since 1970 (UTC).</summary>
    public long LastPlayed { get; }

    /// <summary>A host removed this player: they may not sit down until a host lets them in again.</summary>
    public bool Removed { get; }

    /// <summary>How often <see cref="Removed"/> changed, for merging copies: the higher revision counts, at a tie "removed".</summary>
    public int Revision { get; }

    /// <summary>
    /// One entry from two copies of the same player: the state of the higher revision (at a tie, removed wins, so that
    /// copies settle), the name of the more recent game.
    /// </summary>
    public static GroupMember Merge(GroupMember a, GroupMember b)
    {
        if (a == null || b == null || a.Key != b.Key)
        {
            throw new ArgumentException("Two entries of the same player are needed.");
        }

        var state = a.Revision != b.Revision ? (a.Revision > b.Revision ? a : b) : (b.Removed && !a.Removed ? b : a);
        var recent = b.LastPlayed > a.LastPlayed ? b : a;
        return new GroupMember(a.Key, recent.Name, Math.Max(a.LastPlayed, b.LastPlayed), state.Removed, state.Revision);
    }

    /// <summary>True when both say the same (as <see cref="Merge"/> sees it).</summary>
    public bool SameAs(GroupMember? other) =>
        other != null && other.Key == Key && other.Name == Name && other.LastPlayed == LastPlayed && other.Removed == Removed && other.Revision == Revision;
}

/// <summary>
/// The group's unfinished game: everything needed to set it up again (seed, the progress at its
/// start) and the placements made so far, each with the control values to check it against when
/// it is placed again.
/// </summary>
public sealed class OpenGame
{
    public const int MaxMoves = 5_000;

    /// <summary>Different players named in <see cref="Placers"/> at most (the file stores one byte per placement).</summary>
    public const int MaxPlacerNames = 64;

    /// <summary>A full copy, with the placements and (if known) who placed them.</summary>
    /// <param name="placers">The player's name per placement, "" where unknown; null: all unknown.</param>
    /// <param name="unlocks">When the game's unlocks take effect; fixed when the game begins.</param>
    /// <param name="settings">How the game is played (mode, rules); null: Classic, as games were played before settings existed.</param>
    /// <param name="hearts">The hearts the game began with; the placements use no others.</param>
    public OpenGame(Guid id, int seed, GroupProgress startProgress, long started, long updated, IReadOnlyList<PlacementRecord> moves, IReadOnlyList<string>? placers = null, UnlockTiming unlocks = UnlockTiming.AtOnce, GameSettings? settings = null, HeartStock hearts = default)
        : this(id, seed, startProgress, started, updated, moves?.Count ?? 0, moves != null && moves.Count > 0 ? moves[moves.Count - 1].Score : 0, moves,
            placers ?? Enumerable.Repeat(string.Empty, moves?.Count ?? 0).ToArray(), unlocks, settings, hearts)
    {
    }

    /// <summary>A summary without the placements, as offered to the players in the lobby.</summary>
    public OpenGame(Guid id, int seed, GroupProgress startProgress, long started, long updated, int length, int score, UnlockTiming unlocks = UnlockTiming.AtOnce, GameSettings? settings = null, HeartStock hearts = default)
        : this(id, seed, startProgress, started, updated, length, score, Array.Empty<PlacementRecord>(), Array.Empty<string>(), unlocks, settings, hearts)
    {
    }

    private OpenGame(Guid id, int seed, GroupProgress startProgress, long started, long updated, int length, int score, IReadOnlyList<PlacementRecord>? moves, IReadOnlyList<string> placers, UnlockTiming unlocks, GameSettings? settings, HeartStock hearts)
    {
        if (id == Guid.Empty || started < 0 || updated < 0 || length < 0 || length > MaxMoves || moves == null
            || !UnlockTimings.IsDefined(unlocks)
            || (moves.Count != 0 && moves.Count != length) || placers.Count != moves.Count
            || placers.Any(p => p == null || PlayerName.Clean(p) != p)
            || placers.Where(p => p.Length > 0).Distinct(StringComparer.Ordinal).Count() > MaxPlacerNames
            || !HeartTable.Fits(hearts, moves))
        {
            throw new ArgumentException("Invalid open game.");
        }

        Id = id;
        Seed = seed;
        StartProgress = startProgress ?? throw new ArgumentNullException(nameof(startProgress));
        Started = started;
        Updated = updated;
        Length = length;
        Score = score;
        Moves = moves.ToArray();
        Placers = placers.ToArray();
        Unlocks = unlocks;
        Settings = settings ?? GameSettings.Classic;
        Hearts = hearts;
    }

    public Guid Id { get; }

    public int Seed { get; }

    /// <summary>The group's progress when the game began: the game is set up with exactly this again.</summary>
    public GroupProgress StartProgress { get; }

    public long Started { get; }

    public long Updated { get; }

    /// <summary>Placements made so far.</summary>
    public int Length { get; }

    /// <summary>Score after the last placement.</summary>
    public int Score { get; }

    /// <summary>The placements in order; empty in a summary (see <see cref="HasMoves"/>).</summary>
    public IReadOnlyList<PlacementRecord> Moves { get; }

    /// <summary>Who placed each of <see cref="Moves"/>: the player's name, "" where unknown (older files); empty in a summary.</summary>
    public IReadOnlyList<string> Placers { get; }

    /// <summary>When what the game unlocks takes effect: at once, or (games begun before 0.3.0) from the next game on.</summary>
    public UnlockTiming Unlocks { get; }

    /// <summary>How the game is played; a continued game keeps its settings.</summary>
    public GameSettings Settings { get; }

    /// <summary>The hearts the game began with; what the group unlocks later counts from its next game on.</summary>
    public HeartStock Hearts { get; }

    /// <summary>False for a summary: the placements are not included.</summary>
    public bool HasMoves => Moves.Count == Length;

    /// <summary>
    /// The game with these placements. Where <paramref name="placers"/> does not know who placed
    /// one, this copy's player is kept while both records are the same game (up to the first
    /// placement that differs). Names beyond <see cref="MaxPlacerNames"/> different ones count as unknown.
    /// </summary>
    public OpenGame WithMoves(IReadOnlyList<PlacementRecord> moves, IReadOnlyList<string>? placers, long updated)
    {
        if (moves == null)
        {
            throw new ArgumentNullException(nameof(moves));
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        var names = new string[moves.Count];
        var sameGame = HasMoves;
        for (var i = 0; i < moves.Count; i++)
        {
            sameGame = sameGame && i < Length && Group.SameMove(Moves[i], moves[i]);
            var name = PlayerName.Clean(placers != null && i < placers.Count ? placers[i] : null);
            if (name.Length == 0 && sameGame)
            {
                name = Placers[i];
            }

            if (name.Length > 0 && !known.Contains(name))
            {
                if (known.Count < MaxPlacerNames)
                {
                    known.Add(name);
                }
                else
                {
                    name = string.Empty;
                }
            }

            names[i] = name;
        }

        return new OpenGame(Id, Seed, StartProgress, Started, Math.Max(Updated, updated), moves, names, Unlocks, Settings, Hearts);
    }

    /// <summary>This copy, with the players <paramref name="other"/> knows where this one does not (same placements only).</summary>
    public OpenGame WithPlacersFrom(OpenGame other)
    {
        if (other == null || other.Id != Id || !HasMoves || !other.HasMoves || Placers.All(p => p.Length > 0))
        {
            return this;
        }

        // The other copy's WithMoves keeps its players along the placements both have in common.
        var completed = other.WithMoves(Moves, Placers, Updated).Placers;
        return completed.SequenceEqual(Placers, StringComparer.Ordinal) ? this : new OpenGame(Id, Seed, StartProgress, Started, Updated, Moves, completed, Unlocks, Settings, Hearts);
    }

    /// <summary>This copy under another rule for its unlocks (the rule the game is played with).</summary>
    public OpenGame WithUnlocks(UnlockTiming unlocks) => WithStart(unlocks, Started);

    /// <summary>This copy with the host's rule for its unlocks and the host's moment of its beginning (the same in every copy).</summary>
    public OpenGame WithStart(UnlockTiming unlocks, long started) =>
        unlocks == Unlocks && started == Started ? this : new OpenGame(Id, Seed, StartProgress, started, Math.Max(Updated, started), Length, Score, Moves, Placers, unlocks, Settings, Hearts);

    /// <summary>This copy, shown as these settings say; how the game itself is played stays (<see cref="GameSettings.WithDisplayOf"/>).</summary>
    public OpenGame WithDisplayOf(GameSettings settings)
    {
        var shown = Settings.WithDisplayOf(settings);
        return shown.Equals(Settings) ? this : new OpenGame(Id, Seed, StartProgress, Started, Updated, Length, Score, Moves, Placers, Unlocks, shown, Hearts);
    }

    /// <summary>This copy as a group file's last section completes it: the hearts it began with and those on its placements.</summary>
    internal OpenGame WithHearts(HeartStock hearts, IReadOnlyList<PlacementRecord> moves) =>
        new OpenGame(Id, Seed, StartProgress, Started, Updated, Length, Score, moves, Placers, Unlocks, Settings, hearts);

    public OpenGame Summary() => new OpenGame(Id, Seed, StartProgress, Started, Updated, Length, Score, Unlocks, Settings, Hearts);

    /// <summary>
    /// The game as an entry of the group's history: up to its last saved placement, with the
    /// players known for its placements (or <paramref name="players"/>, the host's count at its end).
    /// </summary>
    public GameRecord Record(GameEnding ending, int score, long ended, GroupProgress reached, IReadOnlyList<PlayerTally>? players = null, int heartPoints = 0) =>
        new GameRecord(
            Id,
            Started,
            Math.Max(Started, ended),
            Settings,
            ending,
            Math.Max(0, score),
            Length,
            NewlyUnlocked(StartProgress, reached),
            players ?? (HasMoves ? GameTally.Count(Moves, Placers) : Array.Empty<PlayerTally>()),
            heartPoints);

    /// <summary>Rewards completed in <paramref name="reached"/> that were not at <paramref name="start"/>.</summary>
    public static int NewlyUnlocked(GroupProgress start, GroupProgress reached)
    {
        var count = 0;
        foreach (var entry in (reached ?? throw new ArgumentNullException(nameof(reached))).Rewards)
        {
            if (entry.Value == GroupProgress.RewardCompleted
                && !((start ?? throw new ArgumentNullException(nameof(start))).Rewards.TryGetValue(entry.Key, out var before) && before == GroupProgress.RewardCompleted))
            {
                count++;
            }
        }

        return count;
    }
}

/// <summary>
/// A fixed round of players with its own progress, its unfinished game and a note of the games
/// it finished or dropped. Every member keeps a full copy; copies are merged so that progress is
/// never lost and a finished game never comes back. Immutable: every change returns a new group.
/// </summary>
public sealed class Group
{
    /// <summary>Entries in the member list, removed players included: enough for every friend who ever sat down.</summary>
    public const int MaxMembers = 64;
    public const int MaxClosedGames = 64;
    public const int MaxKeyLength = 40;

    public Group(
        Guid id,
        long created,
        long lastPlayed,
        IEnumerable<GroupMember> members,
        GroupProgress progress,
        OpenGame? open,
        IEnumerable<Guid> closed,
        int gamesFinished,
        int bestScore,
        string? title = null,
        IEnumerable<GameRecord>? history = null,
        long titleChanged = 0,
        string? host = null,
        int heartSteps = 0)
    {
        if (id == Guid.Empty || created < 0 || lastPlayed < 0 || gamesFinished < 0 || bestScore < 0 || titleChanged < 0 || heartSteps < 0
            || (!string.IsNullOrEmpty(host) && !IsPlayerKey(host)))
        {
            throw new ArgumentException("Invalid group.");
        }

        var memberList = (members ?? throw new ArgumentNullException(nameof(members))).ToList();
        var closedList = (closed ?? throw new ArgumentNullException(nameof(closed))).ToList();
        var historyList = (history ?? Array.Empty<GameRecord>()).ToList();
        if (historyList.Count > GameHistory.MaxGames || historyList.Select(r => r.Id).Distinct().Count() != historyList.Count
            || (open != null && historyList.Any(r => r.Id == open.Id)))
        {
            throw new ArgumentException("Invalid history.");
        }

        if (memberList.Count > MaxMembers || memberList.Select(m => m.Key).Distinct(StringComparer.Ordinal).Count() != memberList.Count
            || closedList.Count > MaxClosedGames || closedList.Distinct().Count() != closedList.Count || closedList.Contains(Guid.Empty)
            || (open != null && closedList.Contains(open.Id)))
        {
            throw new ArgumentException("Invalid members or games.");
        }

        Id = id;
        Created = created;
        LastPlayed = lastPlayed;
        Members = memberList.ToArray();
        Progress = progress ?? throw new ArgumentNullException(nameof(progress));
        Open = open;
        Closed = closedList.ToArray();
        GamesFinished = gamesFinished;
        BestScore = bestScore;
        Title = CleanTitle(title);
        TitleChanged = titleChanged;
        History = GameHistory.Order(historyList);
        Host = host ?? string.Empty;
        HeartSteps = heartSteps;
    }

    public Guid Id { get; }

    public long Created { get; }

    public long LastPlayed { get; }

    public IReadOnlyList<GroupMember> Members { get; }

    public GroupProgress Progress { get; }

    /// <summary>The unfinished game, if any.</summary>
    public OpenGame? Open { get; }

    /// <summary>Games finished or dropped, newest last: copies of them are not taken up again.</summary>
    public IReadOnlyList<Guid> Closed { get; }

    public int GamesFinished { get; }

    /// <summary>The best result of a finished game, its hearts included.</summary>
    public int BestScore { get; }

    /// <summary>
    /// How far the group is on the path to its hearts (<see cref="HeartPath"/>). Counted on its own, as the history
    /// forgets old games.
    /// </summary>
    public int HeartSteps { get; }

    /// <summary>The name its founder gave the group (or a player gave it later); empty for groups named after their members.</summary>
    public string Title { get; }

    /// <summary>
    /// When a player last renamed the group (Unix milliseconds); 0 while it has the founder's name. Copies take the
    /// most recent name.
    /// </summary>
    public long TitleChanged { get; }

    /// <summary>The group's last games (finished or abandoned), the most recent last; see <see cref="GameHistory"/>.</summary>
    public IReadOnlyList<GameRecord> History { get; }

    /// <summary>
    /// The player whose save game this is: who founded it. Only they open a table with it; the others sit down at that
    /// table (a game always goes out from its host). Empty for groups saved before hosts were noted: the first player
    /// who opens one becomes its host (<see cref="HostedBy"/>). Copies of guests never change it.
    /// </summary>
    public string Host { get; }

    /// <summary>A new group, starting from the given progress (the game's new-player state), with its founder as host.</summary>
    public static Group New(Guid id, long now, GroupProgress progress, string? title = null, string? host = null) =>
        new Group(id, now, now, Array.Empty<GroupMember>(), progress, null, Array.Empty<Guid>(), 0, 0, title, null, 0, host);

    /// <summary>A group name as it may be stored and shown: like a player name, but empty when nothing usable is left.</summary>
    public static string CleanTitle(string? title) => PlayerName.Clean(title);

    /// <summary>A player key: short printable ASCII without spaces.</summary>
    public static bool IsPlayerKey(string? key) =>
        !string.IsNullOrEmpty(key) && key!.Length <= MaxKeyLength && key.All(c => c > ' ' && c <= '~');

    /// <summary>True for a player who may sit down at the group's table (a member who was not removed).</summary>
    public bool IsMember(string? key) => key != null && Members.Any(m => m.Key == key && !m.Removed);

    /// <summary>True for a player a host has removed from the group.</summary>
    public bool IsRemoved(string? key) => key != null && Members.Any(m => m.Key == key && m.Removed);

    /// <summary>
    /// True for the player who may open a table with this group: its host, or anyone who was not removed while it has
    /// none yet (a group saved before hosts were noted).
    /// </summary>
    public bool MayHost(string? key) => IsPlayerKey(key) && !IsRemoved(key) && (Host.Length == 0 || Host == key);

    /// <summary>The group with <paramref name="key"/> as its host if it has none yet (it is opened for the first time since).</summary>
    public Group HostedBy(string key)
    {
        if (!IsPlayerKey(key))
        {
            throw new ArgumentException("Invalid player.", nameof(key));
        }

        return Host.Length > 0 ? this : WithHost(key);
    }

    /// <summary>The same group with the given host (empty: none noted); for the host's desk, which keeps its own.</summary>
    internal Group WithHost(string host) =>
        new Group(Id, Created, LastPlayed, Members, Progress, Open, Closed, GamesFinished, BestScore, Title, History, TitleChanged, host, HeartSteps);

    /// <summary>The same group this far on the path to its hearts, if it is not farther already (test runs).</summary>
    public Group WithHeartSteps(int steps) =>
        steps <= HeartSteps ? this : new Group(Id, Created, LastPlayed, Members, Progress, Open, Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, steps);

    /// <summary>The members who may sit down; the removed ones are left out.</summary>
    public IReadOnlyList<GroupMember> ActiveMembers => Members.Where(m => !m.Removed).ToList();

    /// <summary>
    /// The group without <paramref name="key"/>'s right to sit down (also for a player who has not been a member yet:
    /// whoever sat at the table is named by <paramref name="name"/>).
    /// </summary>
    public Group Remove(string key, string name, long now) => WithMemberState(key, name, removed: true, now);

    /// <summary>The group with <paramref name="key"/> let in again.</summary>
    public Group Readmit(string key, long now) => WithMemberState(key, string.Empty, removed: false, now);

    private Group WithMemberState(string key, string name, bool removed, long now)
    {
        if (!IsPlayerKey(key) || now < 0)
        {
            throw new ArgumentException("Invalid player.", nameof(key));
        }

        var known = Members.FirstOrDefault(m => m.Key == key);
        if (known == null && !removed)
        {
            return this;
        }

        if (known != null && known.Removed == removed)
        {
            return this;
        }

        // One more than any revision this copy knows: the change wins over every copy it has seen.
        // Saturating, so that a copy with the highest revision (a forged one, from before copies were checked) cannot break it.
        var top = Members.Count > 0 ? Members.Max(m => m.Revision) : 0;
        var revision = top < int.MaxValue ? top + 1 : int.MaxValue;
        var entry = new GroupMember(key, known?.Name ?? name, known?.LastPlayed ?? 0, removed, revision);
        var members = Members.Where(m => m.Key != key).Append(entry);
        return new Group(Id, Created, LastPlayed, members, Progress, Open, Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, HeartSteps);
    }

    /// <summary>What the group is called: its title, or else the members' names (<see cref="MemberNames"/>).</summary>
    public string Name(int maxNames = 4) => Title.Length > 0 ? Title : MemberNames(maxNames);

    /// <summary>The members' names in alphabetical order, the first few of them and how many else ("Jonas, Lea +2").</summary>
    public string MemberNames(int maxNames = 4)
    {
        var names = Members.Where(m => !m.Removed).Select(m => m.Name).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        var shown = string.Join(", ", names.Take(maxNames));
        return names.Count > maxNames ? shown + " +" + (names.Count - maxNames).ToString(System.Globalization.CultureInfo.InvariantCulture) : shown;
    }

    /// <summary>Adds or refreshes members (the players of a game).</summary>
    public Group WithMembers(IEnumerable<GroupMember> players)
    {
        var merged = MergeMembers(Members, players ?? throw new ArgumentNullException(nameof(players)));
        var lastPlayed = merged.Count > 0 ? Math.Max(LastPlayed, merged.Max(m => m.LastPlayed)) : LastPlayed;
        return new Group(Id, Created, lastPlayed, merged, Progress, Open, Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, HeartSteps);
    }

    /// <summary>A game begins: it becomes the open game (an open game with another id is dropped).</summary>
    /// <param name="unlocks">The rule the game is played with; a continued game keeps its placements under it.</param>
    /// <param name="settings">How a new game is played (null: Classic); a continued game keeps its own and only takes over how it is shown.</param>
    /// <param name="started">
    /// When the game began, as the host recorded it (null: <paramref name="now"/>, or for a continued game its own): every
    /// copy of the group, and so every copy of its history, keeps the host's moment.
    /// </param>
    /// <param name="hearts">The hearts a new game begins with (null: what the group has unlocked, if the game is played with hearts); a continued game keeps its own.</param>
    public Group StartGame(Guid gameId, int seed, GroupProgress startProgress, long now, UnlockTiming unlocks = UnlockTiming.AtOnce, GameSettings? settings = null, long? started = null, HeartStock? hearts = null)
    {
        if (started < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(started));
        }

        if (Open != null && Open.Id == gameId)
        {
            // Continued: the saved placements stay until the game has gone past them (RecordMoves).
            var continued = Open.WithStart(unlocks, started ?? Open.Started);
            continued = settings != null ? continued.WithDisplayOf(settings) : continued;
            return new Group(Id, Created, Math.Max(LastPlayed, now), Members, Progress, continued, Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, HeartSteps);
        }

        // An open game with another id is abandoned: it goes into the history as far as it got.
        var history = Open != null ? Abandon(Open) : History;
        var closed = Open != null ? AddClosed(Closed, Open.Id) : Closed.ToList();
        closed.Remove(gameId);
        var open = new OpenGame(gameId, seed, startProgress, started ?? now, Math.Max(now, started ?? now), Array.Empty<PlacementRecord>(), null, unlocks, settings,
            hearts ?? ((settings ?? GameSettings.Classic).UsesHearts ? HeartPath.StockAt(HeartSteps) : HeartStock.None));
        return new Group(Id, Created, Math.Max(LastPlayed, now), Members, GroupProgress.Merge(Progress, startProgress), open, closed, GamesFinished, BestScore, Title,
            history.Where(r => r.Id != gameId), TitleChanged, Host, HeartSteps);
    }

    /// <summary>The game goes on: its placements so far and the progress reached with them.</summary>
    /// <param name="placers">Who placed each of <paramref name="moves"/> ("" where unknown; the saved player stays then).</param>
    public Group RecordMoves(IReadOnlyList<PlacementRecord> moves, IReadOnlyList<string>? placers, GroupProgress reached, long now)
    {
        if (Open == null)
        {
            throw new InvalidOperationException("No open game.");
        }

        if (moves == null)
        {
            throw new ArgumentNullException(nameof(moves));
        }

        // While a continued game is placed again, the saved placements are the longer record.
        var open = Open.HasMoves && moves.Count < Open.Length && IsStartOf(moves, Open.Moves)
            ? Open
            : Open.WithMoves(moves, placers, now);
        return new Group(Id, Created, Math.Max(LastPlayed, now), Members, GroupProgress.Merge(Progress, reached), open, Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, HeartSteps);
    }

    /// <summary>The open game reached its end: it is closed and goes into the history.</summary>
    /// <param name="players">Tiles and points per player as the host counted them; null: counted from the saved placements.</param>
    /// <param name="heartPoints">What the hearts brought on top of <paramref name="score"/>.</param>
    public Group FinishGame(int score, GroupProgress reached, long now, IReadOnlyList<PlayerTally>? players = null, int heartPoints = 0)
    {
        var total = (int)Math.Min(int.MaxValue, Math.Max(0L, score) + heartPoints);
        var closed = Open != null ? AddClosed(Closed, Open.Id) : Closed.ToList();
        var history = Open != null
            ? GameHistory.Add(History, Open.Record(GameEnding.Finished, score, now, reached ?? throw new ArgumentNullException(nameof(reached)), players, heartPoints))
            : History;
        return new Group(Id, Created, Math.Max(LastPlayed, now), Members, GroupProgress.Merge(Progress, reached), null, closed,
            GamesFinished + 1, Math.Max(BestScore, total), Title, history, TitleChanged, Host, HeartPath.Advance(HeartSteps, total));
    }

    /// <summary>The players chose a new game instead of the open one; what it unlocked stays.</summary>
    public Group DiscardOpenGame()
    {
        if (Open == null)
        {
            return this;
        }

        return new Group(Id, Created, LastPlayed, Members, Progress, null, AddClosed(Closed, Open.Id), GamesFinished, BestScore, Title, Abandon(Open), TitleChanged, Host, HeartSteps);
    }

    /// <summary>The same group without the placements of its open game: what the host shows the others in the lobby.</summary>
    /// <summary>A player renamed the group: the new name, stamped so that every copy takes it (empty keeps the old name).</summary>
    public Group Rename(string? title, long now)
    {
        var clean = CleanTitle(title);
        if (clean.Length == 0 || clean == Title)
        {
            return this;
        }

        return new Group(Id, Created, LastPlayed, Members, Progress, Open, Closed, GamesFinished, BestScore, clean, History,
            Math.Max(Math.Max(0L, now), TitleChanged < long.MaxValue ? TitleChanged + 1 : long.MaxValue), Host, HeartSteps);
    }

    /// <summary>
    /// The name two copies agree on: the more recently renamed one; at the same time (both the founder's) the first
    /// copy's unless only the second has one.
    /// </summary>
    private static (string Title, long Changed) NewerTitle(Group first, Group second)
    {
        if (second.TitleChanged > first.TitleChanged)
        {
            return (second.Title, second.TitleChanged);
        }

        if (first.TitleChanged > second.TitleChanged)
        {
            return (first.Title, first.TitleChanged);
        }

        return (first.Title.Length > 0 ? first.Title : second.Title, first.TitleChanged);
    }

    public Group Summary() => new Group(Id, Created, LastPlayed, Members, Progress, Open?.Summary(), Closed, GamesFinished, BestScore, Title, History, TitleChanged, Host, HeartSteps);

    /// <summary>
    /// Merges two full copies of the same group: members and finished games of both, per entry the
    /// higher progress, the better statistics, the first copy's host (the second's if the first has none). Of two open games the longer one (same game) or the
    /// more recent one (different games) stays; the other counts as dropped, so merges settle.
    /// Games either copy has finished or dropped never come back.
    /// </summary>
    public static Group Merge(Group mine, Group theirs)
    {
        if (mine == null)
        {
            throw new ArgumentNullException(nameof(mine));
        }

        if (theirs == null)
        {
            throw new ArgumentNullException(nameof(theirs));
        }

        if (mine.Id != theirs.Id)
        {
            throw new ArgumentException("Different groups.", nameof(theirs));
        }

        var closed = mine.Closed.ToList();
        foreach (var id in theirs.Closed)
        {
            closed = AddClosed(closed, id);
        }

        var history = GameHistory.Merge(mine.History, theirs.History);
        var title = NewerTitle(mine, theirs);
        var candidates = new[] { mine.Open, theirs.Open }
            .Where(o => o != null && o.HasMoves && !closed.Contains(o.Id) && !history.Any(r => r.Id == o.Id)).Select(o => o!).ToList();
        OpenGame? open = null;
        if (candidates.Count == 1)
        {
            open = candidates[0];
        }
        else if (candidates.Count == 2)
        {
            var first = candidates[0];
            var second = candidates[1];
            if (first.Id == second.Id)
            {
                // The longer record stays; who placed what may be known only to the other copy, and
                // a game one copy knows as begun under the old rule keeps it.
                open = second.Length > first.Length ? second.WithPlacersFrom(first) : first.WithPlacersFrom(second);
                open = open.WithUnlocks(UnlockTimings.Merge(first.Unlocks, second.Unlocks));
            }
            else
            {
                open = second.Updated > first.Updated ? second : first;
                closed = AddClosed(closed, open == first ? second.Id : first.Id);
            }
        }

        // An open game that the other copy knows as finished is dropped by the filter above; its
        // id is in the closed list already.
        return new Group(
            mine.Id,
            Math.Min(mine.Created, theirs.Created),
            Math.Max(mine.LastPlayed, theirs.LastPlayed),
            MergeMembers(mine.Members, theirs.Members),
            GroupProgress.Merge(mine.Progress, theirs.Progress),
            open,
            closed,
            Math.Max(mine.GamesFinished, theirs.GamesFinished),
            Math.Max(mine.BestScore, theirs.BestScore),
            title.Title,
            history,
            title.Changed,
            // A copy's host stays; one that has none yet takes the other's. A host's own desk keeps its own (TakeCopy).
            mine.Host.Length > 0 ? mine.Host : theirs.Host,
            Math.Max(mine.HeartSteps, theirs.HeartSteps));
    }

    /// <summary>How far a guest's time stamps may lie ahead of the host's clock (clocks differ a little): one day in milliseconds.</summary>
    public const long MaxClockAhead = 24L * 60 * 60 * 1000;

    /// <summary>
    /// Host: the part of a guest's copy that may go into the host's copy (<paramref name="host"/>), to merge with it. A
    /// guest's word counts for what the games left in its copy (placements, progress, finished games), never for who
    /// belongs to the group or whose it is: the host's members and host stay (a group from before hosts were noted
    /// also takes members it does not know yet, never removed ones), the host's open game is neither closed nor replaced
    /// by another, and time stamps from the future (which would win every later merge) are left out.
    /// </summary>
    public static Group FromGuest(Group host, Group copy, long now)
    {
        if (host == null)
        {
            throw new ArgumentNullException(nameof(host));
        }

        if (copy == null)
        {
            throw new ArgumentNullException(nameof(copy));
        }

        if (host.Id != copy.Id)
        {
            throw new ArgumentException("Different groups.", nameof(copy));
        }

        var latest = Math.Max(0L, now) < long.MaxValue - MaxClockAhead ? Math.Max(0L, now) + MaxClockAhead : long.MaxValue;
        var hostsOpen = host.Open?.Id;
        IEnumerable<GroupMember> members = host.Members;
        if (host.Host.Length == 0)
        {
            members = members.Concat(copy.Members
                .Where(m => !m.Removed && !host.Members.Any(k => k.Key == m.Key))
                .Select(m => new GroupMember(m.Key, m.Name, Math.Min(m.LastPlayed, latest))));
        }

        var open = copy.Open;
        if (open != null && ((host.Open != null && open.Id != host.Open.Id) || open.Started > latest || open.Updated > latest
            || (host.Open != null && open.Hearts != host.Open.Hearts)))
        {
            open = null;
        }

        var titled = copy.TitleChanged <= latest;
        return new Group(
            copy.Id,
            host.Created,
            Math.Min(copy.LastPlayed, latest),
            MergeMembers(members, Array.Empty<GroupMember>()),
            copy.Progress,
            open,
            copy.Closed.Where(id => id != hostsOpen),
            copy.GamesFinished,
            copy.BestScore,
            titled ? copy.Title : string.Empty,
            copy.History.Where(r => r.Id != hostsOpen && r.Started <= latest && r.Ended <= latest),
            titled ? copy.TitleChanged : 0,
            host.Host,
            copy.HeartSteps);
    }

    /// <summary>
    /// What the host told everyone at the start of a game, taken into this player's copy: members,
    /// progress, finished games, statistics and (for a copy that does not know yet) whose save game it is. The open game
    /// is set up separately; an open game the host knows as finished is dropped here. Only for the group's own host
    /// (<see cref="GroupDesk.BeginAsGuest"/> checks that).
    /// </summary>
    public Group TakeOver(Group header)
    {
        if (header == null)
        {
            throw new ArgumentNullException(nameof(header));
        }

        if (header.Id != Id)
        {
            throw new ArgumentException("Different groups.", nameof(header));
        }

        var closed = Closed.ToList();
        foreach (var id in header.Closed)
        {
            closed = AddClosed(closed, id);
        }

        var history = GameHistory.Merge(History, header.History);
        var title = NewerTitle(header, this);
        var open = Open != null && !closed.Contains(Open.Id) && !history.Any(r => r.Id == Open.Id) ? Open : null;
        return new Group(
            Id,
            Math.Min(Created, header.Created),
            Math.Max(LastPlayed, header.LastPlayed),
            MergeMembers(Members, header.Members),
            GroupProgress.Merge(Progress, header.Progress),
            open,
            closed,
            Math.Max(GamesFinished, header.GamesFinished),
            Math.Max(BestScore, header.BestScore),
            title.Title,
            history,
            title.Changed,
            // A copy's host never changes; one without a host yet (saved before hosts were noted) takes the table's.
            Host.Length > 0 ? Host : header.Host,
            Math.Max(HeartSteps, header.HeartSteps));
    }

    /// <summary>
    /// True when taking <paramref name="mine"/> into the host's copy (of which <paramref name="offered"/>
    /// is the summary) would change nothing: then a guest need not send it.
    /// </summary>
    public static bool AddsNothing(Group offered, Group mine)
    {
        if (offered == null || mine == null || offered.Id != mine.Id)
        {
            return true;
        }

        var progressKnown = GroupProgress.Merge(offered.Progress, mine.Progress).Equals(offered.Progress);
        var membersKnown = mine.Members.All(m => offered.Members.Any(o => o.Key == m.Key && GroupMember.Merge(o, m).SameAs(o)));
        var closedKnown = mine.Closed.All(offered.Closed.Contains);
        var openKnown = mine.Open == null
            || offered.Closed.Contains(mine.Open.Id)
            || (offered.Open != null && offered.Open.Id == mine.Open.Id && offered.Open.Length >= mine.Open.Length
                && UnlockTimings.Merge(offered.Open.Unlocks, mine.Open.Unlocks) == offered.Open.Unlocks);
        var titleKnown = NewerTitle(offered, mine) == (offered.Title, offered.TitleChanged);
        var historyKnown = GameHistory.Covers(offered.History, mine.History);
        return progressKnown && membersKnown && closedKnown && openKnown && titleKnown && historyKnown
            && offered.GamesFinished >= mine.GamesFinished && offered.BestScore >= mine.BestScore && offered.HeartSteps >= mine.HeartSteps;
    }

    /// <summary>True when <paramref name="part"/> is the beginning of <paramref name="whole"/> (same cells, turns and tiles).</summary>
    public static bool IsStartOf(IReadOnlyList<PlacementRecord> part, IReadOnlyList<PlacementRecord> whole)
    {
        if (part == null || whole == null || part.Count > whole.Count)
        {
            return false;
        }

        for (var i = 0; i < part.Count; i++)
        {
            if (!SameMove(part[i], whole[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The same placement with the same outcome; the running number may differ between recordings.</summary>
    public static bool SameMove(PlacementRecord a, PlacementRecord b) =>
        a.Q == b.Q && a.R == b.R && a.Rotation == b.Rotation && a.TileSeed == b.TileSeed && a.IsQuestTile == b.IsQuestTile
        && a.PlacedByPlayer == b.PlacedByPlayer && a.Score == b.Score && a.StackHeight == b.StackHeight
        && a.GeneratedTiles == b.GeneratedTiles && a.QuestState == b.QuestState && a.Heart == b.Heart;

    /// <summary>The history with this open game in it as abandoned, if anything was placed in it.</summary>
    private IReadOnlyList<GameRecord> Abandon(OpenGame open) =>
        open.Length > 0 ? GameHistory.Add(History, open.Record(GameEnding.Abandoned, open.Score, open.Updated, Progress)) : History;

    private static List<GroupMember> MergeMembers(IEnumerable<GroupMember> first, IEnumerable<GroupMember> second)
    {
        var byKey = new Dictionary<string, GroupMember>(StringComparer.Ordinal);
        foreach (var member in first.Concat(second))
        {
            byKey[member.Key] = byKey.TryGetValue(member.Key, out var known) ? GroupMember.Merge(known, member) : member;
        }

        // If there are ever too many, the removed players stay (so that they stay out) and the most recent members.
        return byKey.Values.OrderByDescending(m => m.Removed).ThenByDescending(m => m.LastPlayed).ThenBy(m => m.Key, StringComparer.Ordinal)
            .Take(MaxMembers).ToList();
    }

    private static List<Guid> AddClosed(IEnumerable<Guid> closed, Guid id)
    {
        var list = closed.Where(c => c != id).ToList();
        list.Add(id);
        while (list.Count > MaxClosedGames)
        {
            list.RemoveAt(0);
        }

        return list;
    }
}
