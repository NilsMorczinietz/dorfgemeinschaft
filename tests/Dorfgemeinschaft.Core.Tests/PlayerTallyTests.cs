using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>The statistics at the end of a game: who placed how many tiles and gained how many points.</summary>
public class PlayerTallyTests
{
    private static PlacementRecord Scored(int index, int score) => GroupTests.Move(index, score);

    [Fact]
    public void EachPlacementCountsForItsPlayerWithTheScoreItAdded()
    {
        var moves = new[] { Scored(1, 10), Scored(2, 25), Scored(3, 60), Scored(4, 65), Scored(5, 105) };
        var placers = new[] { "Anna", "Ben", "Anna", "", "Ben" };

        var tally = GameTally.Count(moves, placers);

        // In the order they first placed; the unknown placement counts for nobody.
        Assert.Equal(new[] { new PlayerTally("Anna", 2, 45), new PlayerTally("Ben", 2, 55) }, tally);
        Assert.Equal(new PlayerTally("Anna", 1, 10), GameTally.Count(moves.Take(1).ToList(), placers).Single());
        Assert.Empty(GameTally.Count(moves, Array.Empty<string>()));
        Assert.Empty(GameTally.Count(Array.Empty<PlacementRecord>(), placers));
    }

    [Fact]
    public void WithMorePlayersThanFitThoseWithTheMostTilesStay()
    {
        var names = Enumerable.Range(0, GameTally.MaxEntries + 2).Select(i => "P" + i).ToList();
        var placers = new List<string>();
        foreach (var name in names)
        {
            // P0 and P1 place one tile each, everyone else two.
            placers.AddRange(Enumerable.Repeat(name, name is "P0" or "P1" ? 1 : 2));
        }

        var moves = Enumerable.Range(1, placers.Count).Select(i => Scored(i, i * 10)).ToList();
        var tally = GameTally.Count(moves, placers);

        Assert.Equal(names.Skip(2), tally.Select(t => t.Name));
        Assert.All(tally, t => Assert.Equal(2, t.Tiles));
    }

    [Fact]
    public void ATallyThatIsNotCleanIsRefused()
    {
        static byte[] Packet(params PlayerTally[] tally) => MessageCodec.Encode(new GameOverMessage(500, tally));

        Assert.True(MessageCodec.TryDecode(Packet(new PlayerTally("Anna", 3, 40), new PlayerTally("Ben", 2, 30)), out var decoded));
        Assert.Equal(new[] { new PlayerTally("Anna", 3, 40), new PlayerTally("Ben", 2, 30) }, Assert.IsType<GameOverMessage>(decoded).Tally);

        Assert.False(MessageCodec.TryDecode(Packet(new PlayerTally("Anna", 3, 40), new PlayerTally("Anna", 2, 30)), out _));
        Assert.False(MessageCodec.TryDecode(Packet(new PlayerTally(" Anna", 3, 40)), out _));
        Assert.False(MessageCodec.TryDecode(Packet(new PlayerTally("<b>", 3, 40)), out _));
        Assert.False(MessageCodec.TryDecode(Packet(new PlayerTally("Anna", MessageCodec.MaxRecordedEvents + 1, 40)), out _));

        // A negative count (the points end 12 bytes before the packet: the end time and the points of the hearts follow), and more entries than there may be.
        var negative = Packet(new PlayerTally("Anna", 3, 40));
        negative[negative.Length - 1 - 12] = 0xFF;
        Assert.False(MessageCodec.TryDecode(negative, out _));
        var many = Packet(Enumerable.Range(0, GameTally.MaxEntries).Select(i => new PlayerTally("P" + i, 1, 1)).ToArray());
        many[5]++;
        Assert.False(MessageCodec.TryDecode(many, out _));

        // Longer lists are cut where the packet ends.
        var cut = new GameOverMessage(1, Enumerable.Range(0, GameTally.MaxEntries + 3).Select(i => new PlayerTally("P" + i, 1, 1)).ToArray());
        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(cut), out decoded));
        Assert.Equal(GameTally.MaxEntries, Assert.IsType<GameOverMessage>(decoded).Tally.Count);
    }

    [Fact]
    public void TheEndOfTheGameIsTheHosts()
    {
        var packet = MessageCodec.Encode(new GameOverMessage(500, new[] { new PlayerTally("Anna", 3, 40) }, 1_766_000_000_123));
        Assert.True(MessageCodec.TryDecode(packet, out var decoded));
        Assert.Equal(1_766_000_000_123, Assert.IsType<GameOverMessage>(decoded).Ended);

        // A cut packet; a negative time is refused (the points of the hearts follow it).
        Assert.False(MessageCodec.TryDecode(packet.Take(packet.Length - 1).ToArray(), out _));
        packet[packet.Length - 5] = 0xFF;
        Assert.False(MessageCodec.TryDecode(packet, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GameOverMessage(1, Array.Empty<PlayerTally>(), -1));
    }

    [Fact]
    public void AGroupFileKeepsWhoPlacedWhat()
    {
        var group = GroupTests.Sample(moves: 0).RecordMoves(GroupTests.Moves(4), new[] { "Anna", "Ben", "", "Anna" }, GroupTests.Progress(), 1_300);
        Assert.Equal(new[] { "Anna", "Ben", "", "Anna" }, group.Open!.Placers);

        var file = GroupCodec.EncodeFile(group);
        Assert.True(GroupCodec.TryDecodeFile(file, out var read));
        Assert.Equal(group.Open.Placers, read!.Open!.Placers);
        Assert.Equal(file, GroupCodec.EncodeFile(read));

        // A guest's copy carries them to the host; a summary does not.
        Assert.True(GroupCodec.TryDecodeCopy(GroupCodec.EncodeCopy(4, group), out _, out var copy));
        Assert.Equal(group.Open.Placers, copy!.Open!.Placers);
        Assert.Empty(group.Summary().Open!.Placers);

        // A name that is not clean, and an index past the names.
        var body = GroupTitleTests.BodyOf(file);
        var names = FindSection(body, "Anna", "Ben");
        var hostile = (byte[])body.Clone();
        hostile[names + 2] = (byte)' ';
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, hostile), out _));
        hostile = (byte[])body.Clone();
        hostile[names + 1 + 5 + 4] = 2;
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, hostile), out _));
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, body), out _));
    }

    [Fact]
    public void FilesFromBeforePlayersWereSavedAreStillRead()
    {
        var group = GroupTests.Sample(moves: 3);
        var oldBody = GroupTitleTests.WithoutUnknownPlacers(group);

        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(2, oldBody), out var read));
        Assert.Equal(new[] { "", "", "" }, read!.Open!.Placers);
        Assert.Equal(UnlockTiming.NextGame, read.Open.Unlocks);
        Assert.Equal(GroupCodec.EncodeFile(UnlockTimingTests.WithRule(group, UnlockTiming.NextGame)), GroupCodec.EncodeFile(read));

        // The current version needs the players: without them the file is broken.
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, oldBody), out _));
    }

    [Fact]
    public void WhoPlacedASavedPlacementIsKeptAndMergedButNeverMovedToAnotherPlacement()
    {
        var anna = GroupTests.Sample(moves: 0).RecordMoves(GroupTests.Moves(3), new[] { "Anna", "Ben", "Anna" }, GroupTests.Progress(), 1_300);

        // A guest of a continued game does not know who placed the saved part; the saved players stay.
        var continued = anna.RecordMoves(GroupTests.Moves(5), new[] { "", "", "", "Dora", "Ben" }, GroupTests.Progress(), 1_400);
        Assert.Equal(new[] { "Anna", "Ben", "Anna", "Dora", "Ben" }, continued.Open!.Placers);

        // Another game from the second placement on: those placements are not the saved ones.
        var other = GroupTests.Moves(3);
        other[1] = GroupTests.Move(9);
        Assert.Equal(new[] { "Anna", "", "" }, anna.RecordMoves(other, null, GroupTests.Progress(), 1_400).Open!.Placers);

        // Of two copies of the same game the longer stays, completed from the other.
        var guest = GroupTests.Sample(moves: 0).RecordMoves(GroupTests.Moves(5), new[] { "", "", "", "Dora", "Ben" }, GroupTests.Progress(), 1_500);
        Assert.Equal(new[] { "Anna", "Ben", "Anna", "Dora", "Ben" }, Group.Merge(anna, guest).Open!.Placers);
        Assert.Equal(new[] { "Anna", "Ben", "Anna", "Dora", "Ben" }, Group.Merge(guest, anna).Open!.Placers);
    }

    [Fact]
    public void NamesBeyondTheLimitCountAsUnknown()
    {
        var count = OpenGame.MaxPlacerNames + 3;
        var moves = Enumerable.Range(1, count).Select(i => new PlacementRecord(i, i, -i, i % 6, 1000 + i, false, true, i * 10, 100, i + 5, i * 31)).ToList();
        var group = GroupTests.Sample(moves: 0).RecordMoves(moves, Enumerable.Range(0, count).Select(i => "P" + i).ToArray(), GroupTests.Progress(), 1_300);

        Assert.Equal(OpenGame.MaxPlacerNames, group.Open!.Placers.Count(p => p.Length > 0));
        Assert.Equal(new[] { "", "", "" }, group.Open.Placers.Skip(OpenGame.MaxPlacerNames));
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(group), out var read));
        Assert.Equal(group.Open.Placers, read!.Open!.Placers);
    }

    /// <summary>Where the list of names "a, b, …" starts in a body (at its count byte).</summary>
    private static int FindSection(byte[] body, params string[] names)
    {
        var writer = new PacketWriter();
        writer.WriteByte((byte)names.Length);
        foreach (var name in names)
        {
            writer.WriteString(name);
        }

        var section = writer.ToArray();
        var at = Enumerable.Range(0, body.Length - section.Length + 1).Where(i => body.Skip(i).Take(section.Length).SequenceEqual(section)).ToList();
        Assert.Single(at);
        return at[0];
    }
}
