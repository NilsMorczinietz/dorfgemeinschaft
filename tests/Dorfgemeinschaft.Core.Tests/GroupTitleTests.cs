using System;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Groups founded from the menu carry the name their founder gave them.</summary>
public class GroupTitleTests
{
    private static readonly Guid GroupId = new("22222222-3333-4444-5555-666666666666");

    [Fact]
    public void ATitleIsCleanedAndNamesTheGroup()
    {
        var group = Group.New(GroupId, 1_000, GroupProgress.Empty, "  Die Dorfbande\u0007\u200B ");
        Assert.Equal("Die Dorfbande", group.Title);
        Assert.Equal("Die Dorfbande", group.Name());

        var untitled = Group.New(GroupId, 1_000, GroupProgress.Empty, " \u0007 ")
            .WithMembers(new[] { new GroupMember("steam:2", "Lea", 1_000), new GroupMember("steam:1", "Jonas", 1_000) });
        Assert.Equal(string.Empty, untitled.Title);
        Assert.Equal("Jonas, Lea", untitled.Name());

        // A titled group still lists who plays in it, for its card.
        var titled = Group.New(GroupId, 1_000, GroupProgress.Empty, "Abendrunde").WithMembers(new[]
        {
            new GroupMember("steam:1", "Tim", 1_000), new GroupMember("steam:2", "Anna", 1_000),
            new GroupMember("steam:3", "Ben", 1_000), new GroupMember("steam:4", "Mara", 1_000),
        });
        Assert.Equal("Abendrunde", titled.Name(3));
        Assert.Equal("Anna, Ben, Mara +1", titled.MemberNames(3));
        Assert.Equal(new string('a', 24), Group.New(GroupId, 1_000, GroupProgress.Empty, new string('a', 40)).Title);
    }

    [Fact]
    public void TheTitleStaysThroughEveryChange()
    {
        var group = Titled(GroupTests.Sample(moves: 4), "Abendrunde")
            .FinishGame(300, GroupTests.Progress(1, 9, 2), 2_000)
            .StartGame(Guid.NewGuid(), 5, GroupTests.Progress(1, 9, 2), 2_100)
            .RecordMoves(GroupTests.Moves(2), null, GroupTests.Progress(1, 11, 2), 2_200)
            .DiscardOpenGame()
            .WithMembers(new[] { new GroupMember("steam:9", "Ben", 2_300) });

        Assert.Equal("Abendrunde", group.Title);
        Assert.Equal("Abendrunde", group.Summary().Title);
    }

    [Fact]
    public void FilesAndNetworkDocumentsKeepTheTitle()
    {
        var group = Titled(GroupTests.Sample(moves: 3), "Wiesenfreunde");

        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(group), out var read));
        Assert.Equal("Wiesenfreunde", read!.Title);

        var offer = new GroupOffer(3, GroupPlan.Continue, group.Summary());
        Assert.True(GroupCodec.TryDecodeOffer(GroupCodec.EncodeOffer(offer), out var received));
        Assert.Equal("Wiesenfreunde", received!.Group!.Title);
    }

    [Fact]
    public void FilesFromBeforeTitlesAreStillRead()
    {
        var group = GroupTests.Sample(moves: 3);

        // Version 1: the body without who placed what and without the title at its end.
        var body = WithoutUnknownPlacers(group);
        Assert.Equal(0, body[body.Length - 1]);
        var oldBody = body.Take(body.Length - 1).ToArray();

        Assert.True(GroupCodec.TryDecodeFile(OldFile(1, oldBody), out var read));
        Assert.Equal(string.Empty, read!.Title);
        Assert.Equal(GroupCodec.EncodeFile(UnlockTimingTests.WithRule(group, UnlockTiming.NextGame)), GroupCodec.EncodeFile(read));
    }

    /// <summary>The body of a group file of the current version.</summary>
    internal static byte[] BodyOf(byte[] file)
    {
        var reader = new PacketReader(file);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(reader.TryReadByte(out _));
        }

        Assert.True(reader.TryReadInt32(out var version));
        Assert.Equal(GroupCodec.FileVersion, version);
        Assert.True(reader.TryReadBytes(GroupCodec.MaxDocumentBytes, out var body));
        return body;
    }

    /// <summary>
    /// The body of the group's file as files before version 3 had it: the open game's placements
    /// without who placed them (nobody is known in <paramref name="group"/>), without the rule
    /// for its unlocks (version 4) and without settings and history (version 5).
    /// </summary>
    internal static byte[] WithoutUnknownPlacers(Group group)
    {
        var open = group.Open!;
        Assert.All(open.Placers, p => Assert.Equal(string.Empty, p));
        var body = GameSettingsTests.AsVersion4(group);

        // The same group with a known player differs first where the section begins: no names, then one "unknown" per placement.
        var named = group.RecordMoves(open.Moves, open.Moves.Select(_ => "X").ToArray(), group.Progress, open.Updated);
        var other = GameSettingsTests.AsVersion4(named);
        var at = Enumerable.Range(0, body.Length).First(i => body[i] != other[i]);
        var section = new byte[] { 0 }.Concat(Enumerable.Repeat((byte)0xFF, open.Length)).ToArray();
        Assert.Equal(section, body.Skip(at).Take(section.Length));
        body = body.Take(at).Concat(body.Skip(at + section.Length)).ToArray();

        // Files before version 4 had no rule for the open game's unlocks either; it comes before the placements.
        var rule = UnlockTimingTests.UnlockRuleAt(group);
        Assert.True(rule < at);
        return body.Take(rule).Concat(body.Skip(rule + 1)).ToArray();
    }

    /// <summary>A group file of an older version around this body, with its own checksum.</summary>
    internal static byte[] OldFile(int version, byte[] body)
    {
        var old = new PacketWriter();
        foreach (var b in "DGRP")
        {
            old.WriteByte((byte)b);
        }

        old.WriteInt32(version);
        old.WriteBytes(body);
        var hash = new StateHash();
        foreach (var b in body)
        {
            hash.Add(b);
        }

        old.WriteInt32(hash.Value);
        return old.ToArray();
    }

    [Fact]
    public void ATitleThatIsNotCleanIsRefused()
    {
        var offer = GroupCodec.EncodeOffer(new GroupOffer(1, GroupPlan.NewGame, Titled(GroupTests.Sample(), "Abc").Summary()));
        Assert.True(GroupCodec.TryDecodeOffer(offer, out _));

        // The title is the last thing in the document: a control character in it.
        var hostile = offer.ToArray();
        hostile[hostile.Length - 2] = 0x07;
        Assert.False(GroupCodec.TryDecodeOffer(hostile, out _));

        // Spaces around it would not have survived cleaning either.
        hostile[hostile.Length - 2] = (byte)' ';
        hostile[hostile.Length - 1] = (byte)' ';
        Assert.False(GroupCodec.TryDecodeOffer(hostile, out _));
    }

    [Fact]
    public void MergesAndTheHostsHeaderKeepATitle()
    {
        var titled = Titled(GroupTests.Sample(moves: 3), "Abendrunde");
        var untitled = GroupTests.Sample(moves: 5);

        Assert.Equal("Abendrunde", Group.Merge(untitled, titled).Title);
        Assert.Equal("Abendrunde", Group.Merge(titled, untitled).Title);
        Assert.Equal("Abendrunde", untitled.TakeOver(titled.Summary()).Title);
        Assert.Equal("Abendrunde", titled.TakeOver(untitled.Summary()).Title);

        // A guest whose copy has the title the host lacks sends it.
        Assert.False(Group.AddsNothing(untitled.Summary(), Titled(untitled, "Abendrunde")));
        Assert.True(Group.AddsNothing(Titled(untitled, "Abendrunde").Summary(), untitled));
    }

    private static Group Titled(Group group, string title) =>
        new(group.Id, group.Created, group.LastPlayed, group.Members, group.Progress, group.Open, group.Closed, group.GamesFinished, group.BestScore, title);
}
