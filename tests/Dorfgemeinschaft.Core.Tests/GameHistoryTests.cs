using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>A group's history: which games it played, how, and how well (group file version 5).</summary>
public class GameHistoryTests
{
    private static readonly GameSettings Quick = GameSettings.ForMode(SharedMode.Quick);

    private static Guid Id(int n) => new($"cccccccc-0000-0000-0000-{n:000000000000}");

    private static GameRecord Record(int n, long ended, GameEnding ending = GameEnding.Finished, int score = 100, int tiles = 10, params PlayerTally[] players) =>
        new(Id(n), Math.Max(0, ended - 50), ended, GameSettings.Classic, ending, score, tiles, 0, players);

    [Fact]
    public void AFinishedGameGoesIntoTheHistoryWithEverythingThatMatters()
    {
        var group = Group.New(Id(900), 1_000, GroupTests.Progress())
            .StartGame(Id(1), 7, GroupTests.Progress(), 1_100, UnlockTiming.AtOnce, Quick)
            .RecordMoves(GroupTests.Moves(4), new[] { "Anna", "Ben", "Anna", "Ben" }, GroupTests.Progress(rewardState: 2), 1_200);

        var players = new[] { new PlayerTally("Anna", 2, 70), new PlayerTally("Ben", 2, 50) };
        var finished = group.FinishGame(120, GroupTests.Progress(rewardState: 2), 1_300, players);

        var record = Assert.Single(finished.History);
        Assert.Equal(Id(1), record.Id);
        Assert.Equal(1_100, record.Started);
        Assert.Equal(1_300, record.Ended);
        Assert.Equal(Quick, record.Settings);
        Assert.Equal(GameEnding.Finished, record.Ending);
        Assert.Equal(120, record.Score);
        Assert.Equal(4, record.Tiles);
        Assert.Equal(1, record.Unlocked);
        Assert.Equal(players, record.Players);
        Assert.Null(finished.Open);
        Assert.Equal(1, finished.GamesFinished);
    }

    [Fact]
    public void AGameLeftForAnotherIsRecordedAsAbandonedAndAnEmptyOneIsNot()
    {
        var played = GroupTests.Sample(moves: 3);
        var abandoned = played.StartGame(Id(2), 9, GroupTests.Progress(), 2_000);
        var record = Assert.Single(abandoned.History);
        Assert.Equal(GameEnding.Abandoned, record.Ending);
        Assert.Equal(3, record.Tiles);
        Assert.Equal(played.Open!.Score, record.Score);

        // Counted from the saved placements: who placed which tile.
        var discarded = GroupTests.Sample(moves: 0).RecordMoves(GroupTests.Moves(3), new[] { "Nils", "Anna", "Nils" }, GroupTests.Progress(), 1_300).DiscardOpenGame();
        Assert.Equal(new[] { "Nils", "Anna" }, Assert.Single(discarded.History).Players.Select(p => p.Name));

        var empty = GroupTests.Sample(moves: 0);
        Assert.Empty(empty.StartGame(Id(3), 9, GroupTests.Progress(), 2_000).History);
        Assert.Empty(empty.DiscardOpenGame().History);
    }

    [Fact]
    public void HistoriesMergeToTheSameOnEveryCopy()
    {
        var a = new[] { Record(1, 100), Record(2, 200, GameEnding.Abandoned, tiles: 5) };
        var b = new[] { Record(2, 210, tiles: 9), Record(3, 150) };

        var ab = GameHistory.Merge(a, b);
        var ba = GameHistory.Merge(b, a);

        Assert.Equal(ab.Select(r => r.Id), ba.Select(r => r.Id));
        Assert.True(ab.Zip(ba, (x, y) => x.SameAs(y)).All(same => same));
        Assert.Equal(GameHistory.Hash(ab), GameHistory.Hash(ba));
        Assert.Equal(new[] { Id(1), Id(3), Id(2) }, ab.Select(r => r.Id));

        // The finished record of game 2 wins over the abandoned one.
        Assert.Equal(GameEnding.Finished, ab[2].Ending);
        Assert.True(GameHistory.Covers(ab, a));
        Assert.True(GameHistory.Covers(ab, b));
        Assert.False(GameHistory.Covers(a, b));
    }

    [Fact]
    public void BetterIsAStrictOrderSoEveryCopyPicksTheSameRecord()
    {
        var records = new[]
        {
            Record(1, 100), Record(1, 100, GameEnding.Abandoned), Record(1, 100, tiles: 11), Record(1, 120),
            Record(1, 100, score: 101), Record(1, 100, players: new PlayerTally("Anna", 1, 1)),
            new GameRecord(Id(1), 40, 100, Quick, GameEnding.Finished, 100, 10, 0, null),
            new GameRecord(Id(1), 50, 100, GameSettings.Classic, GameEnding.Finished, 100, 10, 2, null),
        };

        foreach (var x in records)
        {
            foreach (var y in records)
            {
                Assert.Same(GameRecord.Better(x, y), GameRecord.Better(y, x));
                Assert.Equal(x.SameAs(y), ReferenceEquals(x, y));
            }
        }
    }

    [Fact]
    public void OnlyTheNewestGamesAreKept()
    {
        var many = Enumerable.Range(1, GameHistory.MaxGames + 5).Select(n => Record(n, n * 10L)).ToList();
        var kept = GameHistory.Merge(many, Array.Empty<GameRecord>());

        Assert.Equal(GameHistory.MaxGames, kept.Count);
        Assert.Equal(Id(6), kept[0].Id);
        Assert.Equal(Id(GameHistory.MaxGames + 5), kept[kept.Count - 1].Id);
        Assert.Throws<ArgumentException>(() => new Group(Id(900), 0, 0, Array.Empty<GroupMember>(), GroupProgress.Empty, null, Array.Empty<Guid>(), 0, 0, null, many));
    }

    [Fact]
    public void AGroupRefusesAHistoryThatIsNotOne()
    {
        static Group With(OpenGame? open, params GameRecord[] history) =>
            new(Id(900), 0, 0, Array.Empty<GroupMember>(), GroupProgress.Empty, open, Array.Empty<Guid>(), 0, 0, null, history);

        Assert.Throws<ArgumentException>(() => With(null, Record(1, 10), Record(1, 20)));
        var open = new OpenGame(Id(1), 1, GroupProgress.Empty, 0, 0, 3, 50);
        Assert.Throws<ArgumentException>(() => With(open, Record(1, 10)));
        Assert.Throws<ArgumentException>(() => Record(4, 10, players: new[] { new PlayerTally("Anna", 1, 1), new PlayerTally("Anna", 2, 2) }));
        Assert.Throws<ArgumentException>(() => Record(4, 10, players: new PlayerTally("<b>", 1, 1)));
        Assert.Throws<ArgumentException>(() => Record(4, 10, score: -1));
        Assert.Throws<ArgumentException>(() => new GameRecord(Guid.Empty, 0, 0, GameSettings.Classic, GameEnding.Finished, 0, 0, 0, null));
        Assert.Throws<ArgumentException>(() => new GameRecord(Id(5), 0, 0, GameSettings.Classic, (GameEnding)7, 0, 0, 0, null));
    }

    [Fact]
    public void TheHistoryIsSavedAndReadBackExactly()
    {
        var group = GroupTests.Sample(moves: 3)
            .FinishGame(130, GroupTests.Progress(rewardState: 1), 1_500, new[] { new PlayerTally("Nils", 2, 80), new PlayerTally("Anna", 1, 50) })
            .StartGame(Id(7), 5, GroupTests.Progress(), 1_600, UnlockTiming.AtOnce, GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.Water, 9))
            .RecordMoves(GroupTests.Moves(2), null, GroupTests.Progress(), 1_700);

        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(group), out var read));
        Assert.Equal(GameHistory.Hash(group.History), GameHistory.Hash(read!.History));
        Assert.True(group.History.Zip(read.History, (x, y) => x.SameAs(y)).All(same => same));
        Assert.Equal(group.Open!.Settings, read.Open!.Settings);
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(read));
    }

    [Fact]
    public void EveryDamagedHistoryIsRefusedWithoutThrowing()
    {
        var group = GroupTests.Sample(moves: 2)
            .FinishGame(90, GroupTests.Progress(), 1_500, new[] { new PlayerTally("Nils", 2, 90) })
            .StartGame(Id(8), 5, GroupTests.Progress(), 1_600, UnlockTiming.AtOnce, Quick);
        var file = GroupCodec.EncodeFile(group);

        for (var length = 0; length < file.Length; length++)
        {
            Assert.False(GroupCodec.TryDecodeFile(file.Take(length).ToArray(), out _));
        }

        for (var i = 0; i < file.Length; i++)
        {
            for (var bit = 0; bit < 8; bit++)
            {
                var flipped = (byte[])file.Clone();
                flipped[i] ^= (byte)(1 << bit);

                // Whatever is read back is a valid group (the checks hold) or nothing; it never throws.
                if (GroupCodec.TryDecodeFile(flipped, out var read))
                {
                    Assert.NotNull(read);
                    Assert.True(read!.History.Count <= GameHistory.MaxGames);
                }
            }
        }
    }

    [Fact]
    public void ACopyThatKnowsMoreGamesIsNotNothing()
    {
        var offered = GroupTests.Sample(moves: 3);
        var mine = offered.Summary();
        Assert.True(Group.AddsNothing(offered, offered));

        var withHistory = new Group(offered.Id, offered.Created, offered.LastPlayed, offered.Members, offered.Progress, offered.Open, offered.Closed,
            offered.GamesFinished, offered.BestScore, offered.Title, new[] { Record(1, 500) });
        Assert.False(Group.AddsNothing(offered, withHistory));
        Assert.True(Group.AddsNothing(withHistory, offered));
        Assert.NotNull(mine);
    }

    [Fact]
    public void PagesShowTheNewestFirst()
    {
        var history = Enumerable.Range(1, 19).Select(n => Record(n, n * 10L)).ToList();

        Assert.Equal(3, GameHistory.PageCount(history.Count, 8));
        Assert.Equal(1, GameHistory.PageCount(0, 8));
        Assert.Equal(Enumerable.Range(12, 8).Reverse().Select(Id), GameHistory.Page(history, 0, 8).Select(r => r.Id));
        Assert.Equal(new[] { Id(3), Id(2), Id(1) }, GameHistory.Page(history, 2, 8).Select(r => r.Id));
        Assert.Equal(GameHistory.Page(history, 2, 8).Select(r => r.Id), GameHistory.Page(history, 99, 8).Select(r => r.Id));
        Assert.Equal(GameHistory.Page(history, 0, 8).Select(r => r.Id), GameHistory.Page(history, -3, 8).Select(r => r.Id));
        Assert.Empty(GameHistory.Page(Array.Empty<GameRecord>(), 0, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameHistory.Page(history, 0, 0));
    }

    [Fact]
    public void TheAverageCountsFinishedGamesOnly()
    {
        Assert.Equal(0, GameHistory.AverageScore(Array.Empty<GameRecord>()));
        Assert.Equal(151, GameHistory.AverageScore(new[] { Record(1, 10, score: 100), Record(2, 20, score: 201), Record(3, 30, GameEnding.Abandoned, score: 5) }));
    }
}
