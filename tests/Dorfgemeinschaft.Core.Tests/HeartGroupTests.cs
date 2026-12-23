using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Hearts in a save game: the group's path, the stock and the hearts of its open game, the history, files old and new.</summary>
public class HeartGroupTests
{
    private static readonly Guid Second = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly GroupMember[] Nils = { new("steam:1", "Nils", 2_000) };

    /// <summary>A group 16 steps along (two red hearts) with an open game that has one of its hearts on the board.</summary>
    private static Group WithHeartOnBoard(int moves = 4)
    {
        var group = GroupTests.Sample().DiscardOpenGame().WithHeartSteps(16).StartGame(Second, 5, GroupTests.Progress(), 2_000);
        var placements = GroupTests.Moves(moves);
        placements[1] = placements[1].WithHeart(HeartKind.Red);
        return group.RecordMoves(placements, null, GroupTests.Progress(), 2_100);
    }

    private static byte[] Rewrite(Group group, Action<byte[]> change)
    {
        var body = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group));
        change(body);
        return GroupTitleTests.RawFile(GroupCodec.FileVersion, body);
    }

    [Fact]
    public void AFinishedGameTakesTheGroupAlongThePathAndItsHeartsCount()
    {
        var group = GroupTests.Sample();
        Assert.Equal(0, group.HeartSteps);
        Assert.Equal(HeartStock.None, group.Open!.Hearts);

        var finished = group.FinishGame(8_840, GroupTests.Progress(), 2_000, null, heartPoints: 220);
        Assert.Equal(9, finished.HeartSteps);
        Assert.Equal(9_060, finished.BestScore);
        var record = Assert.Single(finished.History);
        Assert.Equal((8_840, 220, 9_060), (record.Score, record.HeartPoints, record.Total));

        // From the next game on, for every one of its games.
        var next = finished.StartGame(Second, 5, GroupTests.Progress(), 3_000);
        Assert.Equal(new HeartStock(1, 0), next.Open!.Hearts);
        Assert.Equal(HeartStock.None, finished.StartGame(Second, 5, GroupTests.Progress(), 3_000, settings: GameSettings.Classic.WithHearts(false)).Open!.Hearts);

        // An abandoned game brings no steps.
        Assert.Equal(9, next.DiscardOpenGame().HeartSteps);
    }

    [Fact]
    public void AnOpenGameKeepsTheHeartsItBeganWith()
    {
        var group = WithHeartOnBoard();
        Assert.Equal(new HeartStock(2, 0), group.Open!.Hearts);
        var further = group.WithHeartSteps(60);
        Assert.Equal(new HeartStock(2, 0), further.Open!.Hearts);
        Assert.Equal(60, further.WithHeartSteps(10).HeartSteps);

        // Continued, even with hearts switched off for new games meanwhile.
        var desk = new GroupDesk(new[] { further }, "steam:1");
        desk.Choose(further);
        var begun = desk.BeginAsHost(1, Nils, 3_000, newSettings: GameSettings.Classic.WithHearts(false));
        Assert.Equal(new HeartStock(2, 0), begun.Hearts);
        Assert.True(begun.Settings.UsesHearts);
        Assert.Equal(HeartKind.Red, begun.Restore[1].Heart);
    }

    [Fact]
    public void EveryChangeOfTheGroupKeepsItsSteps()
    {
        var group = WithHeartOnBoard();
        var changed = new[]
        {
            group.Rename("Wiesenfreunde", 3_000),
            group.Remove("steam:2", "Anna", 3_000),
            group.Remove("steam:2", "Anna", 3_000).Readmit("steam:2", 3_100),
            group.WithMembers(new[] { new GroupMember("steam:9", "Dora", 3_000) }),
            group.HostedBy("steam:1"),
            group.RecordMoves(group.Open!.Moves, null, GroupTests.Progress(landscaper: 9), 3_000),
            group.DiscardOpenGame(),
            group.Summary(),
            group.TakeOver(GroupTests.Sample().Summary()),
            GroupTests.Sample().TakeOver(group.Summary()),
            Group.Merge(group, GroupTests.Sample()),
            Group.Merge(GroupTests.Sample(), group),
            Group.FromGuest(GroupTests.Sample(), group, 3_000),
        };
        Assert.All(changed, g => Assert.Equal(16, g.HeartSteps));

        // Whoever is further along sends its copy.
        Assert.True(Group.AddsNothing(group.Summary(), group));
        Assert.False(Group.AddsNothing(group.Summary(), group.WithHeartSteps(17)));
    }

    [Fact]
    public void FilesAndCopiesKeepEverythingAboutHearts()
    {
        var group = GroupTests.Sample().FinishGame(8_840, GroupTests.Progress(), 1_900, null, 220).WithHeartSteps(55).StartGame(Second, 5, GroupTests.Progress(), 2_000);
        var placements = GroupTests.Moves(9);
        placements[2] = placements[2].WithHeart(HeartKind.Red);
        placements[8] = placements[8].WithHeart(HeartKind.Gold);
        group = group.RecordMoves(placements, null, GroupTests.Progress(), 2_100);

        var file = GroupCodec.EncodeFile(group);
        Assert.True(GroupCodec.TryDecodeFile(file, out var read));
        Assert.True(GroupCodec.TryDecodeCopy(GroupCodec.EncodeCopy(3, group), out _, out var copy));
        foreach (var g in new[] { read!, copy! })
        {
            Assert.Equal(55, g.HeartSteps);
            Assert.Equal(new HeartStock(3, 1), g.Open!.Hearts);
            Assert.Equal(placements, g.Open.Moves);
            Assert.Equal(220, Assert.Single(g.History).HeartPoints);
            Assert.Equal(file, GroupCodec.EncodeFile(g));
        }

        // The offer has no placements and so no hearts on them, but the stock and the steps.
        Assert.True(GroupCodec.TryDecodeOffer(GroupCodec.EncodeOffer(new GroupOffer(1, GroupPlan.Continue, group.Summary())), out var offer));
        Assert.Equal((55, new HeartStock(3, 1)), (offer!.Group!.HeartSteps, offer.Group.Open!.Hearts));
    }

    [Fact]
    public void BrokenHeartsInAFileAreRefused()
    {
        // At the end: steps (4), red, gold, count, [index (4), kind], points of the one game in the history (4).
        var group = WithHeartOnBoard();
        Assert.Single(group.History);
        Assert.True(GroupCodec.TryDecodeFile(Rewrite(group, _ => { }), out _));

        foreach (var (fromEnd, value) in new (int, byte)[]
        {
            (13, 0x80), // the highest byte of the steps: negative
            (12, 4), // four red hearts
            (12, 0), // fewer in the stock than on the board
            (11, 2), // two golden ones
            (10, 5), // more placements with one than hearts
            (9, 40), // a placement the game does not have
            (5, 0), // a heart that is none
            (5, 2), // golden, but there is none
            (5, 3), // no such kind
            (1, 0x80), // negative points
            (3, 0x10), // more points than hearts can bring
        })
        {
            Assert.False(GroupCodec.TryDecodeFile(Rewrite(group, body => body[body.Length - fromEnd] = value), out _), $"byte {fromEnd} from the end = {value}");
        }

        // The same placement twice.
        var two = WithHeartOnBoard();
        var placements = two.Open!.Moves.ToArray();
        placements[3] = placements[3].WithHeart(HeartKind.Red);
        two = two.RecordMoves(placements, null, GroupTests.Progress(), 2_200);
        Assert.True(GroupCodec.TryDecodeFile(Rewrite(two, _ => { }), out _));
        Assert.False(GroupCodec.TryDecodeFile(Rewrite(two, body => body[body.Length - 9] = 1), out _));
    }

    [Fact]
    public void TheModelTakesNoMoreHeartsThanTheStockHas()
    {
        var group = WithHeartOnBoard();
        var placements = GroupTests.Moves(4).Select(m => m.WithHeart(HeartKind.Red)).ToList();
        Assert.Throws<ArgumentException>(() => group.RecordMoves(placements, null, GroupTests.Progress(), 2_200));
        Assert.Throws<ArgumentException>(() => group.WithHeartSteps(20).FinishGame(1, GroupTests.Progress(), 3_000, null, HeartValue.MaxTotal + 1));
    }

    [Fact]
    public void AGroupFromBeforeHeartsHasTheStepsOfItsGames()
    {
        // Two finished games and an abandoned one in the history, and an open one without hearts.
        var group = GroupTests.Sample().FinishGame(8_840, GroupTests.Progress(), 1_300)
            .StartGame(Second, 5, GroupTests.Progress(), 1_400, hearts: HeartStock.None).FinishGame(2_100, GroupTests.Progress(), 1_500)
            .StartGame(Guid.NewGuid(), 6, GroupTests.Progress(), 1_600, hearts: HeartStock.None).RecordMoves(new[] { GroupTests.Move(1, 5_000) }, null, GroupTests.Progress(), 1_700).DiscardOpenGame()
            .StartGame(Guid.NewGuid(), 7, GroupTests.Progress(), 1_800, hearts: HeartStock.None).RecordMoves(GroupTests.Moves(3), null, GroupTests.Progress(), 1_900);
        Assert.Equal(3, group.History.Count);

        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(9, GroupTitleTests.Version9BodyOf(group)), out var read));
        Assert.Equal(10, read!.HeartSteps);
        Assert.Equal(HeartStock.None, read.Open!.Hearts);
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(read));

        // Files from before the history know only the best game.
        var known = new Group(group.Id, 1_000, 1_900, group.Members, group.Progress, null, group.Closed, 7, 16_500);
        var body = GroupTitleTests.Version9BodyOf(known);
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(9, body), out read));
        Assert.Equal(16, read!.HeartSteps);
    }

    [Fact]
    public void AGuestsCopyWithOtherHeartsThanTheHostsGameIsNotTakenIn()
    {
        var host = WithHeartOnBoard(moves: 3);
        var placements = GroupTests.Moves(6);
        placements[1] = placements[1].WithHeart(HeartKind.Red);
        var honest = host.RecordMoves(placements, null, GroupTests.Progress(), 2_500);
        Assert.Equal(6, Group.Merge(host, Group.FromGuest(host, honest, 3_000)).Open!.Length);

        // The same game, but begun with a full stock.
        var greedy = GroupTests.Sample(moves: 0).DiscardOpenGame().StartGame(Second, 5, GroupTests.Progress(), 2_000, hearts: new HeartStock(3, 1))
            .RecordMoves(placements.Select((m, i) => i == 4 ? m.WithHeart(HeartKind.Gold) : m).ToList(), null, GroupTests.Progress(), 2_500);
        var merged = Group.Merge(host, Group.FromGuest(host, greedy, 3_000));
        Assert.Equal(3, merged.Open!.Length);
        Assert.Equal(new HeartStock(2, 0), merged.Open.Hearts);
    }

    [Fact]
    public void AGuestRecordsTheGameWithTheHostsHearts()
    {
        var hosts = WithHeartOnBoard().HostedBy("steam:1");
        var start = new GroupStart(hosts.Summary(), Second, GroupTests.Progress(), 4, UnlockTiming.AtOnce);

        // Without a copy, with the same one, and with one of the game that has other hearts.
        var other = GroupTests.Sample(moves: 0).DiscardOpenGame().StartGame(Second, 5, GroupTests.Progress(), 2_000, hearts: HeartStock.None)
            .RecordMoves(GroupTests.Moves(2), null, GroupTests.Progress(), 2_050);
        foreach (var stored in new[] { Array.Empty<Group>(), new[] { hosts }, new[] { other } })
        {
            var desk = new GroupDesk(stored, "steam:2");
            Assert.True(desk.BeginAsGuest(start, "steam:1", 5, 3_000, GameSettings.Classic, new HeartStock(2, 0)));
            Assert.Equal(new HeartStock(2, 0), desk.Current!.Open!.Hearts);
            desk.Progressed(hosts.Open!.Moves, null, GroupTests.Progress(), 3_100);
            Assert.Equal(hosts.Open.Moves, desk.Current!.Open!.Moves);
            Assert.Equal(16, desk.Current.HeartSteps);
            desk.Finished(4_000, GroupTests.Progress(), 3_200, new[] { new PlayerTally("Nils", 4, 4_000) }, 40);
            Assert.Equal(20, desk.Current.HeartSteps);
            Assert.Equal(4_040, Assert.Single(desk.Current.History, r => r.Id == Second).Total);
        }
    }

    [Fact]
    public void ATestRunBeginsWithTheStepsItAsksFor()
    {
        var desk = new GroupDesk(Array.Empty<Group>(), "steam:1");
        desk.Choose(null);
        var begun = desk.BeginAsHost(1, Nils, 2_000, heartSteps: 50);
        Assert.Equal(new HeartStock(3, 1), begun.Hearts);
        Assert.Equal(50, begun.Start.Group.HeartSteps);
        Assert.Equal(HeartStock.None, new GroupDesk(Array.Empty<Group>(), "steam:1").BeginAsHost(1, Nils, 2_000).Hearts);
    }

    [Fact]
    public void TheHistoryAveragesWhatTheGamesBroughtInAll()
    {
        IReadOnlyList<GameRecord> history = GroupTests.Sample().FinishGame(1_000, GroupTests.Progress(), 1_300, null, 200)
            .StartGame(Second, 5, GroupTests.Progress(), 1_400).FinishGame(2_000, GroupTests.Progress(), 1_500, null, 0).History;
        Assert.Equal(1_600, GameHistory.AverageScore(history));
    }
}
