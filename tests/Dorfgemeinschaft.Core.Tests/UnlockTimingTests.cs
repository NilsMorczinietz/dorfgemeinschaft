using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Launch;
using Xunit;
using static Dorfgemeinschaft.Core.Tests.GroupTests;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>
/// When what a group game unlocks takes effect: at once in games begun now, from the next game on in
/// games begun before (files before version 4). A game keeps its rule wherever it goes: in files, in
/// the host's start, in the guests' copies and when copies are merged.
/// </summary>
public class UnlockTimingTests
{
    private static readonly Guid NewGame = new("cccccccc-0000-0000-0000-000000000003");

    /// <summary>The same group, its open game under another rule (nothing else changes).</summary>
    internal static Group WithRule(Group group, UnlockTiming unlocks)
    {
        var open = group.Open!;
        var changed = group.StartGame(open.Id, open.Seed, open.StartProgress, 0, unlocks);
        Assert.Equal(group.LastPlayed, changed.LastPlayed);
        return changed;
    }

    /// <summary>Where the open game's rule sits in the body of the group's file (one byte: 0 at once, 1 next game).</summary>
    internal static int UnlockRuleAt(Group group)
    {
        var atOnce = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(WithRule(group, UnlockTiming.AtOnce)));
        var nextGame = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(WithRule(group, UnlockTiming.NextGame)));
        Assert.Equal(atOnce.Length, nextGame.Length);
        var differences = Enumerable.Range(0, atOnce.Length).Where(i => atOnce[i] != nextGame[i]).ToList();
        var at = Assert.Single(differences);
        Assert.Equal(0, atOnce[at]);
        Assert.Equal(1, nextGame[at]);
        return at;
    }

    private static GroupMember Player(string name, long now) => new("name:" + name.ToLowerInvariant(), name, now);

    [Fact]
    public void ANewGameUnlocksAtOnceAndTheRuleIsSavedWithIt()
    {
        var group = Sample(moves: 3);
        Assert.Equal(UnlockTiming.AtOnce, group.Open!.Unlocks);

        foreach (var unlocks in new[] { UnlockTiming.AtOnce, UnlockTiming.NextGame })
        {
            var saved = WithRule(group, unlocks);
            Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(saved), out var read));
            Assert.Equal(unlocks, read!.Open!.Unlocks);
            Assert.Equal(GroupCodec.EncodeFile(saved), GroupCodec.EncodeFile(read));

            // Placements, summaries and offers keep it.
            Assert.Equal(unlocks, saved.RecordMoves(Moves(5), null, Progress(), 1_300).Open!.Unlocks);
            Assert.Equal(unlocks, saved.Summary().Open!.Unlocks);
            Assert.True(GroupCodec.TryDecodeOffer(GroupCodec.EncodeOffer(new GroupOffer(1, GroupPlan.Continue, saved.Summary())), out var offer));
            Assert.Equal(unlocks, offer!.Group!.Open!.Unlocks);
            Assert.True(GroupCodec.TryDecodeCopy(GroupCodec.EncodeCopy(2, saved), out _, out var copy));
            Assert.Equal(unlocks, copy!.Open!.Unlocks);
        }
    }

    [Fact]
    public void AGameFromAFileBeforeVersion4IsContinuedUnderTheOldRule()
    {
        var group = Sample(moves: 3);
        var file = GroupCodec.EncodeFile(group);
        var body = GroupTitleTests.BodyOf(file);
        var rule = UnlockRuleAt(group);
        var version4 = GameSettingsTests.AsVersion4(group);
        var withoutRule = version4.Take(rule).Concat(version4.Skip(rule + 1)).ToArray();

        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(3, withoutRule), out var read));
        Assert.Equal(UnlockTiming.NextGame, read!.Open!.Unlocks);
        Assert.Equal(group.Open!.Moves, read.Open.Moves);
        Assert.Equal(GroupCodec.EncodeFile(WithRule(group, UnlockTiming.NextGame)), GroupCodec.EncodeFile(read));

        // Saved again, it is a file of the current version that still knows the old rule.
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(read), out var again));
        Assert.Equal(UnlockTiming.NextGame, again!.Open!.Unlocks);

        // Version 4 needs the rule: a body without it is broken there, and one with it is broken in version 3.
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, withoutRule), out _));
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(3, body), out _));

        // A group without an open game has nothing to keep.
        var finished = group.FinishGame(500, Progress(), 1_400);
        var closed = new Group(finished.Id, finished.Created, finished.LastPlayed, finished.Members, finished.Progress, null, finished.Closed, finished.GamesFinished, finished.BestScore);
        var closedBody = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(closed));
        var closedVersion3 = closedBody.Take(closedBody.Length - 1).ToArray(); // without the (empty) history of version 5
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(3, closedVersion3), out var noGame));
        Assert.Null(noGame!.Open);
    }

    [Fact]
    public void AnUnknownRuleIsRefusedInFilesAndStarts()
    {
        var group = Sample(moves: 2);
        var body = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group));
        var rule = UnlockRuleAt(group);
        foreach (var value in new byte[] { 2, 0x7F, 0xFF })
        {
            var broken = (byte[])body.Clone();
            broken[rule] = value;
            Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, broken), out _));

            var start = GroupCodec.EncodeStart(new GroupStart(group.Summary(), NewGame, Progress(), 2, UnlockTiming.AtOnce));
            start[start.Length - 1] = value;
            Assert.False(GroupCodec.TryDecodeStart(start, out _));
        }

        Assert.Throws<ArgumentException>(() => new GroupStart(group.Summary(), NewGame, Progress(), 0, (UnlockTiming)2));
        Assert.Throws<ArgumentException>(() => new OpenGame(NewGame, 1, Progress(), 0, 0, Moves(1), null, (UnlockTiming)2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GroupDesk(Array.Empty<Group>(), "name:anna").BeginAsHost(1, new[] { Player("Anna", 1) }, 1, (UnlockTiming)2));
    }

    [Fact]
    public void AContinuedGameKeepsItsRuleAndEveryoneHearsIt()
    {
        var legacy = WithRule(Sample(moves: 4), UnlockTiming.NextGame);
        var host = new GroupDesk(new[] { legacy }, "steam:1");
        host.Suggest(new[] { "steam:1", "steam:2" });
        Assert.Equal(GroupPlan.Continue, host.Plan);

        // Even where new games would unlock at once: this game was begun under the old rule.
        var begun = host.BeginAsHost(9, new[] { new GroupMember("steam:1", "Nils", 2_000), new GroupMember("steam:2", "Anna", 2_000) }, 2_000);
        Assert.Equal(UnlockTiming.NextGame, begun.Start.Unlocks);
        Assert.Equal(4, begun.Restore.Count);
        Assert.Equal(UnlockTiming.NextGame, host.Current!.Open!.Unlocks);
        Assert.True(GroupCodec.TryDecodeStart(GroupCodec.EncodeStart(begun.Start), out var heard));
        Assert.Equal(UnlockTiming.NextGame, heard!.Unlocks);

        // A guest's own copy follows the host's rule, whatever it said before.
        var guest = new GroupDesk(new[] { WithRule(Sample(moves: 4), UnlockTiming.AtOnce) }, "steam:2");
        guest.BeginAsGuest(heard!, host.OwnKey, begun.Seed, 2_000);
        Assert.Equal(UnlockTiming.NextGame, guest.Current!.Open!.Unlocks);

        // It stays through the evening and until the game ends.
        foreach (var desk in new[] { host, guest })
        {
            desk.Progressed(Moves(7), null, Progress(landscaper: 7), 2_100);
            Assert.Equal(UnlockTiming.NextGame, desk.Current!.Open!.Unlocks);
            Assert.Equal(7, desk.Current.Open.Length);
        }

        // A new game of the same group unlocks at once again.
        host.NewGameWanted = true;
        var fresh = host.BeginAsHost(10, new[] { new GroupMember("steam:1", "Nils", 3_000) }, 3_000);
        Assert.Equal(UnlockTiming.AtOnce, fresh.Start.Unlocks);
        Assert.Equal(UnlockTiming.AtOnce, host.Current!.Open!.Unlocks);
    }

    [Fact]
    public void ANewGameUnlocksAtOnceUnlessATestRunAsksForTheOldRule()
    {
        foreach (var unlocks in new[] { UnlockTiming.AtOnce, UnlockTiming.NextGame })
        {
            var host = new GroupDesk(Array.Empty<Group>(), "name:anna");
            var begun = unlocks == UnlockTiming.AtOnce
                ? host.BeginAsHost(5, new[] { Player("Anna", 1_000), Player("Ben", 1_000) }, 1_000)
                : host.BeginAsHost(5, new[] { Player("Anna", 1_000), Player("Ben", 1_000) }, 1_000, unlocks);
            Assert.Equal(unlocks, begun.Start.Unlocks);
            Assert.Equal(unlocks, host.Current!.Open!.Unlocks);

            // A guest without a copy of the group takes it from the start.
            var guest = new GroupDesk(Array.Empty<Group>(), "name:ben");
            guest.BeginAsGuest(begun.Start, host.OwnKey, begun.Seed, 1_000);
            Assert.Equal(unlocks, guest.Current!.Open!.Unlocks);
        }
    }

    [Theory]
    [InlineData(UnlockTiming.AtOnce, UnlockTiming.AtOnce, UnlockTiming.AtOnce)]
    [InlineData(UnlockTiming.AtOnce, UnlockTiming.NextGame, UnlockTiming.NextGame)]
    [InlineData(UnlockTiming.NextGame, UnlockTiming.AtOnce, UnlockTiming.NextGame)]
    [InlineData(UnlockTiming.NextGame, UnlockTiming.NextGame, UnlockTiming.NextGame)]
    public void CopiesOfOneGameMergeToTheOldRuleIfEitherKnowsIt(UnlockTiming longer, UnlockTiming shorter, UnlockTiming merged)
    {
        var longCopy = WithRule(Sample(moves: 5), longer);
        var shortCopy = WithRule(Sample(moves: 3), shorter);

        Assert.Equal(merged, Group.Merge(longCopy, shortCopy).Open!.Unlocks);
        Assert.Equal(merged, Group.Merge(shortCopy, longCopy).Open!.Unlocks);
        Assert.Equal(5, Group.Merge(shortCopy, longCopy).Open!.Length);

        // Of the same length too.
        var sameLength = WithRule(Sample(moves: 5), shorter);
        Assert.Equal(merged, Group.Merge(longCopy, sameLength).Open!.Unlocks);
        Assert.Equal(merged, Group.Merge(sameLength, longCopy).Open!.Unlocks);
    }

    [Fact]
    public void AGuestWhoseCopyKnowsTheOldRuleSendsIt()
    {
        var hosts = WithRule(Sample(moves: 5), UnlockTiming.AtOnce);
        var guests = WithRule(Sample(moves: 5), UnlockTiming.NextGame);

        // Nothing else is new, but the host would continue the game under the wrong rule.
        Assert.False(Group.AddsNothing(hosts.Summary(), guests));
        Assert.True(Group.AddsNothing(guests.Summary(), hosts));
        Assert.True(Group.AddsNothing(hosts.Summary(), hosts));

        var desk = new GroupDesk(new[] { hosts }, "steam:1");
        desk.Suggest(new[] { "steam:1", "steam:2" });
        Assert.True(desk.TakeCopy("steam:2", guests, 10_000));
        Assert.Equal(UnlockTiming.NextGame, desk.Selected!.Open!.Unlocks);
        Assert.False(desk.TakeCopy("steam:2", guests, 10_000));
    }

    [Theory]
    [InlineData("at-once", UnlockTiming.AtOnce)]
    [InlineData("next-game", UnlockTiming.NextGame)]
    public void TestRunsCanAskForEitherRule(string value, UnlockTiming expected)
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-bot", "-dorf-unlocks", value }, out var options, out var error), error);
        Assert.Equal(expected, options.Unlocks);

        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-bot" }, out var plain, out _));
        Assert.Equal(UnlockTiming.AtOnce, plain.Unlocks);
    }

    [Theory]
    [InlineData("-dorf-net", "host", "-dorf-unlocks", "next-game")]
    [InlineData("-dorf-net", "client", "-dorf-bot", "-dorf-unlocks", "next-game")]
    [InlineData("-dorf-net", "host", "-dorf-bot", "-dorf-unlocks", "later")]
    [InlineData("-dorf-net", "host", "-dorf-bot", "-dorf-unlocks", "1")]
    [InlineData("-dorf-multiplayer", "-dorf-unlocks", "next-game")]
    public void TheRuleIsOnlyForTheHostOfATestRun(params string[] args)
    {
        Assert.False(LaunchOptions.TryParse(args, out var options, out var error));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Equal(UnlockTiming.AtOnce, options.Unlocks);
    }

    [Fact]
    public void ProgressReachedInAGameStaysWithTheGroupAndTheGameKeepsItsStart()
    {
        // The game's start stays as it was: placed again, the game unlocks again at the same placement.
        var group = Sample(moves: 0);
        var start = group.Open!.StartProgress;
        var unlocked = Progress(landscaper: 100, rewardState: GroupProgress.RewardCompleted);
        var played = group.RecordMoves(Moves(6), null, unlocked, 1_300);
        Assert.Equal(start, played.Open!.StartProgress);
        Assert.Equal(GroupProgress.RewardCompleted, played.Progress.Rewards["reward_bear"]);

        // A new game begins with what the group unlocked.
        var next = played.FinishGame(400, unlocked, 1_400).StartGame(NewGame, 8, played.Progress, 1_500);
        Assert.Equal(GroupProgress.RewardCompleted, next.Open!.StartProgress.Rewards["reward_bear"]);
        Assert.Equal(UnlockTiming.AtOnce, next.Open.Unlocks);
    }
}
