using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Groups;

/// <summary>What the host plans for the game in the lobby.</summary>
public enum GroupPlan
{
    /// <summary>A new group, starting without anything unlocked.</summary>
    NewGroup,

    /// <summary>A new game in an existing group.</summary>
    NewGame,

    /// <summary>The group's open game is continued.</summary>
    Continue,
}

/// <summary>The host's choice in the lobby, shown to everyone: which group, and whether its open game goes on.</summary>
public sealed class GroupOffer
{
    public GroupOffer(int number, GroupPlan plan, Group? group)
    {
        if (number < 0 || (plan == GroupPlan.NewGroup) != (group == null) || (plan == GroupPlan.Continue && group?.Open == null))
        {
            throw new ArgumentException("Invalid offer.");
        }

        Number = number;
        Plan = plan;
        Group = group;
    }

    /// <summary>Counts up with every new offer, so answers to an old one can be told apart.</summary>
    public int Number { get; }

    public GroupPlan Plan { get; }

    /// <summary>A summary of the group (without the placements of its open game); null for a new group.</summary>
    public Group? Group { get; }
}

/// <summary>What everyone sets the game up with: the group, the game's id, the progress it starts from and the rule for its unlocks.</summary>
public sealed class GroupStart
{
    public GroupStart(Group group, Guid gameId, GroupProgress startProgress, int movesToRestore, UnlockTiming unlocks)
    {
        if (gameId == Guid.Empty || movesToRestore < 0 || movesToRestore > OpenGame.MaxMoves || !UnlockTimings.IsDefined(unlocks))
        {
            throw new ArgumentException("Invalid start.");
        }

        Group = group ?? throw new ArgumentNullException(nameof(group));
        GameId = gameId;
        StartProgress = startProgress ?? throw new ArgumentNullException(nameof(startProgress));
        MovesToRestore = movesToRestore;
        Unlocks = unlocks;
    }

    /// <summary>A summary of the group: members, progress, finished games, statistics.</summary>
    public Group Group { get; }

    public Guid GameId { get; }

    /// <summary>Progress at the beginning of this game; everyone's game is set up with exactly this.</summary>
    public GroupProgress StartProgress { get; }

    /// <summary>Placements of a continued game the host places again before anyone's turn.</summary>
    public int MovesToRestore { get; }

    /// <summary>When what the game unlocks takes effect; the same for everyone, and for the placements placed again.</summary>
    public UnlockTiming Unlocks { get; }

    /// <summary>The same start with other members (somebody new took a seat).</summary>
    public GroupStart WithGroup(Group group) => new GroupStart(group, GameId, StartProgress, MovesToRestore, Unlocks);
}

/// <summary>
/// Binary format of group files and of the group data sent in parts over the network. Every count
/// and value is bounded; decoding never throws and rejects anything malformed. Never the game's
/// own save format.
/// </summary>
public static class GroupCodec
{
    /// <summary>Largest group file or network document.</summary>
    public const int MaxDocumentBytes = 256 * 1024;

    /// <summary>
    /// Version 2 added the group's title, version 3 who placed each placement of the open game,
    /// version 4 when the open game's unlocks take effect, version 5 the open game's settings and
    /// the group's history, version 6 which members a host removed, version 7 when the group was last
    /// renamed, version 8 the group's host, version 9 the setting for the hidden stack,
    /// version 10 the hearts (their setting, the group's steps, the open game's, the history's points); older files are still read (no title,
    /// nobody known, unlocks from the next game on as they were played, Classic, no history, nobody removed, the founder's
    /// name, no host noted yet, the stack hidden, steps from the history's points, an open game without hearts).
    /// </summary>
    public const int FileVersion = 10;

    /// <summary>Stands for "who placed it is not known" in the placer index of a placement.</summary>
    private const byte UnknownPlacer = byte.MaxValue;

    private const int FirstFileVersion = 1;

    private static readonly byte[] FileMagic = { (byte)'D', (byte)'G', (byte)'R', (byte)'P' };

    public static byte[] EncodeFile(Group group)
    {
        var body = Document(w => WriteGroup(w, group ?? throw new ArgumentNullException(nameof(group)), withMoves: true));
        var w = new PacketWriter(body.Length + 32);
        foreach (var b in FileMagic)
        {
            w.WriteByte(b);
        }

        w.WriteInt32(FileVersion);
        w.WriteBytes(body);
        w.WriteInt32(Checksum(body));
        return w.ToArray();
    }

    public static bool TryDecodeFile(byte[]? data, out Group? group)
    {
        group = null;
        if (data == null || data.Length > MaxDocumentBytes + 64)
        {
            return false;
        }

        var r = new PacketReader(data);
        foreach (var expected in FileMagic)
        {
            if (!r.TryReadByte(out var b) || b != expected)
            {
                return false;
            }
        }

        if (!r.TryReadInt32(out var version) || version < FirstFileVersion || version > FileVersion || !r.TryReadBytes(MaxDocumentBytes, out var body)
            || !r.TryReadInt32(out var checksum) || !r.AtEnd || checksum != Checksum(body))
        {
            return false;
        }

        return TryDecode(body, reader => ReadGroup(reader, withMoves: true, withTitle: version >= 2, withPlacers: version >= 3, withUnlocks: version >= 4, withHistory: version >= 5,
            withMemberStates: version >= 6, withTitleChanged: version >= 7, withHost: version >= 8, withAllSettings: version == FileVersion, withHearts: version >= 10), out group);
    }

    public static byte[] EncodeOffer(GroupOffer offer) => Document(w =>
    {
        w.WriteInt32((offer ?? throw new ArgumentNullException(nameof(offer))).Number);
        w.WriteByte((byte)offer.Plan);
        if (offer.Group != null)
        {
            WriteGroup(w, offer.Group, withMoves: false);
        }
    });

    public static bool TryDecodeOffer(byte[]? data, out GroupOffer? offer) => TryDecode(data, r =>
    {
        if (!r.TryReadInt32(out var number) || number < 0 || !r.TryReadByte(out var plan) || plan > (byte)GroupPlan.Continue)
        {
            return null;
        }

        Group? group = null;
        if ((GroupPlan)plan != GroupPlan.NewGroup && (group = ReadGroup(r, withMoves: false)) == null)
        {
            return null;
        }

        return new GroupOffer(number, (GroupPlan)plan, group);
    }, out offer);

    /// <summary>A guest's full copy, in answer to the offer with this number.</summary>
    public static byte[] EncodeCopy(int offerNumber, Group group) => Document(w =>
    {
        w.WriteInt32(offerNumber);
        WriteGroup(w, group ?? throw new ArgumentNullException(nameof(group)), withMoves: true);
    });

    public static bool TryDecodeCopy(byte[]? data, out int offerNumber, out Group? group)
    {
        var number = -1;
        var ok = TryDecode(data, r => r.TryReadInt32(out number) && number >= 0 ? ReadGroup(r, withMoves: true) : null, out group);
        offerNumber = ok ? number : -1;
        return ok;
    }

    public static byte[] EncodeStart(GroupStart start) => Document(w =>
    {
        WriteGroup(w, (start ?? throw new ArgumentNullException(nameof(start))).Group, withMoves: false);
        WriteGuid(w, start.GameId);
        WriteProgress(w, start.StartProgress);
        w.WriteInt32(start.MovesToRestore);
        w.WriteByte((byte)start.Unlocks);
    });

    public static bool TryDecodeStart(byte[]? data, out GroupStart? start) => TryDecode(data, r =>
    {
        var group = ReadGroup(r, withMoves: false);
        return group != null && TryReadGuid(r, out var gameId) && ReadProgress(r) is { } progress
            && r.TryReadInt32(out var restore) && restore >= 0 && restore <= OpenGame.MaxMoves
            && TryReadUnlocks(r, out var unlocks)
            ? new GroupStart(group, gameId, progress, restore, unlocks) : null;
    }, out start);

    /// <summary>The members after somebody new took a seat in the running game.</summary>
    public static byte[] EncodeMembers(IReadOnlyList<GroupMember> members) => Document(w => WriteMembers(w, members ?? throw new ArgumentNullException(nameof(members))));

    public static bool TryDecodeMembers(byte[]? data, out IReadOnlyList<GroupMember>? members) =>
        TryDecode(data, r => (IReadOnlyList<GroupMember>?)ReadMembers(r), out members);

    private static byte[] Document(Action<PacketWriter> write)
    {
        var w = new PacketWriter(MaxDocumentBytes);
        write(w);
        return w.ToArray();
    }

    private static bool TryDecode<T>(byte[]? data, Func<PacketReader, T?> read, out T? value)
        where T : class
    {
        value = null;
        if (data == null || data.Length > MaxDocumentBytes)
        {
            return false;
        }

        var r = new PacketReader(data);
        try
        {
            value = read(r);
        }
        catch (ArgumentException)
        {
            // A value the model refuses (a duplicate, an inconsistent count): the data is malformed.
            value = null;
        }

        if (value != null && !r.AtEnd)
        {
            value = null;
        }

        return value != null;
    }

    private static int Checksum(byte[] body)
    {
        var hash = new StateHash();
        foreach (var b in body)
        {
            hash.Add(b);
        }

        return hash.Value;
    }

    private static void WriteGuid(PacketWriter w, Guid id) => w.WriteBytes(id.ToByteArray());

    private static bool TryReadUnlocks(PacketReader r, out UnlockTiming unlocks)
    {
        unlocks = UnlockTiming.AtOnce;
        if (!r.TryReadByte(out var value) || !UnlockTimings.IsDefined((UnlockTiming)value))
        {
            return false;
        }

        unlocks = (UnlockTiming)value;
        return true;
    }

    private static bool TryReadGuid(PacketReader r, out Guid id)
    {
        id = Guid.Empty;
        if (!r.TryReadBytes(16, out var bytes) || bytes.Length != 16)
        {
            return false;
        }

        id = new Guid(bytes);
        return id != Guid.Empty;
    }

    private static void WriteProgress(PacketWriter w, GroupProgress progress)
    {
        w.WriteInt32(progress.Rewards.Count);
        foreach (var entry in progress.Rewards)
        {
            w.WriteString(entry.Key);
            w.WriteByte((byte)entry.Value);
        }

        w.WriteInt32(progress.Challenges.Count);
        foreach (var entry in progress.Challenges)
        {
            w.WriteInt32(entry.Key);
            w.WriteInt32(entry.Value.Level);
            w.WriteInt32(entry.Value.Progress);
        }
    }

    private static GroupProgress? ReadProgress(PacketReader r)
    {
        if (!r.TryReadInt32(out var rewardCount) || rewardCount < 0 || rewardCount > GroupProgress.MaxRewards)
        {
            return null;
        }

        var rewards = new List<KeyValuePair<string, int>>(rewardCount);
        for (var i = 0; i < rewardCount; i++)
        {
            if (!r.TryReadString(out var id) || !r.TryReadByte(out var state))
            {
                return null;
            }

            rewards.Add(new KeyValuePair<string, int>(id, state));
        }

        if (!r.TryReadInt32(out var challengeCount) || challengeCount < 0 || challengeCount > GroupProgress.MaxChallenges)
        {
            return null;
        }

        var challenges = new List<KeyValuePair<int, ChallengeProgress>>(challengeCount);
        for (var i = 0; i < challengeCount; i++)
        {
            if (!r.TryReadInt32(out var id) || !r.TryReadInt32(out var level) || !r.TryReadInt32(out var progress))
            {
                return null;
            }

            challenges.Add(new KeyValuePair<int, ChallengeProgress>(id, new ChallengeProgress(level, progress)));
        }

        // The constructor refuses out-of-range values and repeated ids.
        return new GroupProgress(rewards, challenges);
    }

    private static void WriteMembers(PacketWriter w, IReadOnlyList<GroupMember> members)
    {
        w.WriteByte((byte)members.Count);
        foreach (var member in members)
        {
            w.WriteString(member.Key);
            w.WriteString(member.Name);
            w.WriteInt64(member.LastPlayed);
            w.WriteBool(member.Removed);
            w.WriteInt32(member.Revision);
        }
    }

    /// <param name="withStates">False only for group files before version 6, written before members could be removed.</param>
    private static List<GroupMember>? ReadMembers(PacketReader r, bool withStates = true)
    {
        if (!r.TryReadByte(out var count) || count > Group.MaxMembers)
        {
            return null;
        }

        var members = new List<GroupMember>(count);
        for (var i = 0; i < count; i++)
        {
            if (!r.TryReadString(out var key) || !Group.IsPlayerKey(key) || !r.TryReadString(out var name)
                || !r.TryReadInt64(out var lastPlayed) || lastPlayed < 0)
            {
                return null;
            }

            var removed = false;
            var revision = 0;
            if (withStates && (!r.TryReadBool(out removed) || !r.TryReadInt32(out revision) || revision < 0))
            {
                return null;
            }

            members.Add(new GroupMember(key, name, lastPlayed, removed, revision));
        }

        return members;
    }

    /// <summary>Who placed the placements: the different names once, then one index per placement.</summary>
    private static void WritePlacers(PacketWriter w, IReadOnlyList<string> placers)
    {
        var names = new List<string>();
        var indexOf = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var placer in placers)
        {
            if (placer.Length > 0 && !indexOf.ContainsKey(placer))
            {
                indexOf[placer] = names.Count;
                names.Add(placer);
            }
        }

        w.WriteByte((byte)names.Count);
        foreach (var name in names)
        {
            w.WriteString(name);
        }

        foreach (var placer in placers)
        {
            w.WriteByte(placer.Length > 0 ? (byte)indexOf[placer] : UnknownPlacer);
        }
    }

    private static string[]? ReadPlacers(PacketReader r, int count)
    {
        if (!r.TryReadByte(out var nameCount) || nameCount > OpenGame.MaxPlacerNames)
        {
            return null;
        }

        var names = new List<string>(nameCount);
        for (var i = 0; i < nameCount; i++)
        {
            if (!r.TryReadString(out var name) || name.Length == 0 || PlayerName.Clean(name) != name || names.Contains(name))
            {
                return null;
            }

            names.Add(name);
        }

        var placers = new string[count];
        for (var i = 0; i < count; i++)
        {
            if (!r.TryReadByte(out var index) || (index != UnknownPlacer && index >= nameCount))
            {
                return null;
            }

            placers[i] = index == UnknownPlacer ? string.Empty : names[index];
        }

        return placers;
    }

    private static void WriteMove(PacketWriter w, PlacementRecord move)
    {
        w.WriteInt32(move.Index);
        w.WriteInt32(move.Q);
        w.WriteInt32(move.R);
        w.WriteByte((byte)move.Rotation);
        w.WriteInt32(move.TileSeed);
        w.WriteBool(move.IsQuestTile);
        w.WriteBool(move.PlacedByPlayer);
        w.WriteInt32(move.Score);
        w.WriteInt32(move.StackHeight);
        w.WriteInt32(move.GeneratedTiles);
        w.WriteInt32(move.QuestState);
    }

    private static bool TryReadMove(PacketReader r, out PlacementRecord move)
    {
        move = default;
        if (!r.TryReadInt32(out var index) || index < 0
            || !r.TryReadInt32(out var q) || Math.Abs((long)q) > MessageCodec.MaxCoordinate
            || !r.TryReadInt32(out var row) || Math.Abs((long)row) > MessageCodec.MaxCoordinate
            || !r.TryReadByte(out var rotation) || rotation > RecordingFormat.MaxRotation
            || !r.TryReadInt32(out var tileSeed) || !r.TryReadBool(out var quest) || !r.TryReadBool(out var byPlayer)
            || !r.TryReadInt32(out var score) || !r.TryReadInt32(out var stack) || stack < 0
            || !r.TryReadInt32(out var generated) || generated < 0 || !r.TryReadInt32(out var questState))
        {
            return false;
        }

        move = new PlacementRecord(index, q, row, rotation, tileSeed, quest, byPlayer, score, stack, generated, questState);
        return true;
    }

    private static void WriteGroup(PacketWriter w, Group group, bool withMoves)
    {
        WriteGuid(w, group.Id);
        w.WriteInt64(group.Created);
        w.WriteInt64(group.LastPlayed);
        WriteMembers(w, group.Members);
        WriteProgress(w, group.Progress);
        w.WriteBool(group.Open != null);
        if (group.Open is { } open)
        {
            WriteGuid(w, open.Id);
            w.WriteInt32(open.Seed);
            WriteProgress(w, open.StartProgress);
            w.WriteInt64(open.Started);
            w.WriteInt64(open.Updated);
            w.WriteInt32(open.Length);
            w.WriteInt32(open.Score);
            w.WriteByte((byte)open.Unlocks);
            open.Settings.Write(w);
            var moves = withMoves && open.HasMoves;
            w.WriteBool(moves);
            if (moves)
            {
                foreach (var move in open.Moves)
                {
                    WriteMove(w, move);
                }

                WritePlacers(w, open.Placers);
            }
        }

        w.WriteByte((byte)group.Closed.Count);
        foreach (var id in group.Closed)
        {
            WriteGuid(w, id);
        }

        w.WriteInt32(group.GamesFinished);
        w.WriteInt32(group.BestScore);
        w.WriteString(group.Title);
        w.WriteByte((byte)group.History.Count);
        foreach (var record in group.History)
        {
            WriteRecord(w, record);
        }

        w.WriteInt64(group.TitleChanged);
        w.WriteString(group.Host);
        WriteHearts(w, group, withMoves);
    }

    /// <summary>
    /// The last section of a group, all about hearts: its steps, for the open game the stock it began with and which
    /// placements carry one (few, so by number), and what they brought in each game of the history.
    /// </summary>
    private static void WriteHearts(PacketWriter w, Group group, bool withMoves)
    {
        w.WriteInt32(group.HeartSteps);
        if (group.Open is { } open)
        {
            w.WriteByte((byte)open.Hearts.Red);
            w.WriteByte((byte)open.Hearts.Gold);
            var carried = Enumerable.Range(0, withMoves ? open.Moves.Count : 0).Where(i => open.Moves[i].Heart != HeartKind.None).ToList();
            w.WriteByte((byte)carried.Count);
            foreach (var i in carried)
            {
                w.WriteInt32(i);
                w.WriteByte((byte)open.Moves[i].Heart);
            }
        }

        foreach (var record in group.History)
        {
            w.WriteInt32(record.HeartPoints);
        }
    }

    /// <summary>Reads what <see cref="WriteHearts"/> wrote into the open game and the history read before; false for anything out of range.</summary>
    private static bool TryReadHearts(PacketReader r, bool withMoves, ref OpenGame? open, List<GameRecord> history, out int steps)
    {
        if (!r.TryReadInt32(out steps) || steps < 0)
        {
            return false;
        }

        if (open != null)
        {
            if (!r.TryReadByte(out var red) || !r.TryReadByte(out var gold) || !HeartStock.IsValid(red, gold)
                || !r.TryReadByte(out var count) || count > red + gold || (count > 0 && !withMoves))
            {
                return false;
            }

            var moves = open.Moves.ToArray();
            var last = -1;
            for (var i = 0; i < count; i++)
            {
                if (!r.TryReadInt32(out var at) || at <= last || at >= moves.Length
                    || !r.TryReadByte(out var kind) || kind == (byte)HeartKind.None || !HeartValue.IsDefined((HeartKind)kind))
                {
                    return false;
                }

                last = at;
                moves[at] = moves[at].WithHeart((HeartKind)kind);
            }

            // The model refuses placements with more hearts of a kind than the stock had.
            open = open.WithHearts(new HeartStock(red, gold), moves);
        }

        for (var i = 0; i < history.Count; i++)
        {
            if (!r.TryReadInt32(out var points) || points < 0 || points > HeartValue.MaxTotal)
            {
                return false;
            }

            history[i] = history[i].WithHeartPoints(points);
        }

        return true;
    }

    /// <summary>
    /// The steps of a group saved before there were hearts: its finished games count like later ones, as far as the
    /// history still knows them, and its best game at least.
    /// </summary>
    private static int StepsSoFar(IEnumerable<GameRecord> history, int bestScore) =>
        Math.Max(
            history.Where(r => r.Ending == GameEnding.Finished).Aggregate(0, (steps, r) => HeartPath.Advance(steps, r.Score)),
            HeartPath.StepsFor(bestScore));

    private static void WriteRecord(PacketWriter w, GameRecord record)
    {
        WriteGuid(w, record.Id);
        w.WriteInt64(record.Started);
        w.WriteInt64(record.Ended);
        record.Settings.Write(w);
        w.WriteByte((byte)record.Ending);
        w.WriteInt32(record.Score);
        w.WriteInt32(record.Tiles);
        w.WriteInt32(record.Unlocked);
        w.WriteByte((byte)record.Players.Count);
        foreach (var player in record.Players)
        {
            w.WriteString(player.Name);
            w.WriteInt32(player.Tiles);
            w.WriteInt32(player.Points);
        }
    }

    /// <summary>A history entry exactly as <see cref="WriteRecord"/> writes it; null for any value out of range.</summary>
    private static GameRecord? ReadRecord(PacketReader r, bool withAllSettings)
    {
        if (!TryReadGuid(r, out var id) || !r.TryReadInt64(out var started) || started < 0 || !r.TryReadInt64(out var ended) || ended < 0
            || !GameSettings.TryRead(r, out var settings, fromOlderFile: !withAllSettings) || !r.TryReadByte(out var ending) || ending > (byte)GameEnding.Abandoned
            || !r.TryReadInt32(out var score) || score < 0 || !r.TryReadInt32(out var tiles) || tiles < 0 || tiles > OpenGame.MaxMoves
            || !r.TryReadInt32(out var unlocked) || unlocked < 0 || unlocked > GroupProgress.MaxRewards
            || !r.TryReadByte(out var count) || count > GameTally.MaxEntries)
        {
            return null;
        }

        var players = new List<PlayerTally>(count);
        for (var i = 0; i < count; i++)
        {
            if (!r.TryReadString(out var name) || name.Length == 0 || PlayerName.Clean(name) != name || players.Exists(p => p.Name == name)
                || !r.TryReadInt32(out var playerTiles) || playerTiles < 0 || playerTiles > OpenGame.MaxMoves
                || !r.TryReadInt32(out var points) || points < 0)
            {
                return null;
            }

            players.Add(new PlayerTally(name, playerTiles, points));
        }

        return new GameRecord(id, started, ended, settings!, (GameEnding)ending, score, tiles, unlocked, players);
    }

    /// <param name="withTitle">False only for group files of version 1, written before groups had titles.</param>
    /// <param name="withPlacers">False only for group files before version 3, written before placements had their player.</param>
    /// <param name="withUnlocks">
    /// False only for group files before version 4: their open game was begun when unlocks took
    /// effect from the next game on, and is continued that way.
    /// </param>
    /// <param name="withHistory">False only for group files before version 5: Classic games, no history yet.</param>
    /// <param name="withMemberStates">False only for group files before version 6: nobody removed.</param>
    /// <param name="withTitleChanged">False only for group files before version 7: the founder's name.</param>
    /// <param name="withHost">False only for group files before version 8: no host noted yet.</param>
    /// <param name="withAllSettings">False only for older group files: features of the mod they do not know are at their default.</param>
    /// <param name="withHearts">False only for group files before version 10: <see cref="StepsSoFar"/>.</param>
    private static Group? ReadGroup(PacketReader r, bool withMoves, bool withTitle = true, bool withPlacers = true, bool withUnlocks = true, bool withHistory = true,
        bool withMemberStates = true, bool withTitleChanged = true, bool withHost = true, bool withAllSettings = true, bool withHearts = true)
    {
        if (!TryReadGuid(r, out var id) || !r.TryReadInt64(out var created) || !r.TryReadInt64(out var lastPlayed)
            || ReadMembers(r, withMemberStates) is not { } members || ReadProgress(r) is not { } progress || !r.TryReadBool(out var hasOpen))
        {
            return null;
        }

        OpenGame? open = null;
        if (hasOpen)
        {
            if (!TryReadGuid(r, out var gameId) || !r.TryReadInt32(out var seed) || ReadProgress(r) is not { } startProgress
                || !r.TryReadInt64(out var started) || !r.TryReadInt64(out var updated)
                || !r.TryReadInt32(out var length) || length < 0 || length > OpenGame.MaxMoves
                || !r.TryReadInt32(out var score))
            {
                return null;
            }

            var unlocks = UnlockTiming.NextGame;
            GameSettings? settings = GameSettings.Classic;
            if ((withUnlocks && !TryReadUnlocks(r, out unlocks)) || (withHistory && !GameSettings.TryRead(r, out settings, fromOlderFile: !withAllSettings)) || !r.TryReadBool(out var hasMoves))
            {
                return null;
            }

            if (hasMoves)
            {
                // A copy without its placements is no use where full copies are expected; a
                // summary with placements would be bigger than announced.
                if (!withMoves)
                {
                    return null;
                }

                var moves = new List<PlacementRecord>(length);
                for (var i = 0; i < length; i++)
                {
                    if (!TryReadMove(r, out var move))
                    {
                        return null;
                    }

                    moves.Add(move);
                }

                IReadOnlyList<string>? placers = null;
                if (withPlacers && (placers = ReadPlacers(r, length)) == null)
                {
                    return null;
                }

                open = new OpenGame(gameId, seed, startProgress, started, updated, moves, placers, unlocks, settings);
                if (open.Score != score)
                {
                    return null;
                }
            }
            else
            {
                if (withMoves && length > 0)
                {
                    return null;
                }

                open = new OpenGame(gameId, seed, startProgress, started, updated, length, score, unlocks, settings);
            }
        }

        if (!r.TryReadByte(out var closedCount) || closedCount > Group.MaxClosedGames)
        {
            return null;
        }

        var closed = new List<Guid>(closedCount);
        for (var i = 0; i < closedCount; i++)
        {
            if (!TryReadGuid(r, out var closedId))
            {
                return null;
            }

            closed.Add(closedId);
        }

        if (!r.TryReadInt32(out var finished) || finished < 0 || !r.TryReadInt32(out var best) || best < 0)
        {
            return null;
        }

        // Only a title exactly as it would be stored: nothing a sender could hide in it.
        var title = string.Empty;
        if (withTitle && (!r.TryReadString(out title) || Group.CleanTitle(title) != title))
        {
            return null;
        }

        var history = new List<GameRecord>();
        if (withHistory)
        {
            if (!r.TryReadByte(out var historyCount) || historyCount > GameHistory.MaxGames)
            {
                return null;
            }

            for (var i = 0; i < historyCount; i++)
            {
                if (ReadRecord(r, withAllSettings) is not { } record)
                {
                    return null;
                }

                history.Add(record);
            }

            // Stored in order (by end, then id); anything else was not written by this format.
            var ordered = GameHistory.Order(history);
            if (ordered.Count != history.Count || !ordered.SequenceEqual(history))
            {
                return null;
            }
        }

        var titleChanged = 0L;
        if (withTitleChanged && (!r.TryReadInt64(out titleChanged) || titleChanged < 0))
        {
            return null;
        }

        // Empty (none noted yet) or a player key, nothing else.
        var host = string.Empty;
        if (withHost && (!r.TryReadString(out host) || (host.Length > 0 && !Group.IsPlayerKey(host))))
        {
            return null;
        }

        var heartSteps = 0;
        if (withHearts ? !TryReadHearts(r, withMoves, ref open, history, out heartSteps) : (heartSteps = StepsSoFar(history, best)) < 0)
        {
            return null;
        }

        return new Group(id, created, lastPlayed, members, progress, open, closed, finished, best, title, history, titleChanged, host, heartSteps);
    }
}
