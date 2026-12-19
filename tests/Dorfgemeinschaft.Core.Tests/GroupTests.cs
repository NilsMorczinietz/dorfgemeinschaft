using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class GroupTests
{
    private static readonly Guid GroupId = new("11111111-2222-3333-4444-555555555555");
    private static readonly Guid GameA = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid GameB = new("bbbbbbbb-0000-0000-0000-000000000002");

    internal static GroupProgress Progress(int champion = 0, int landscaper = 0, int rewardState = 0) => new(
        new Dictionary<string, int> { ["reward_bear"] = rewardState, ["reward_boat"] = 1 },
        new Dictionary<int, ChallengeProgress> { [0] = new(champion, 0), [5] = new(0, landscaper) });

    internal static PlacementRecord Move(int index, int score = 0) =>
        new(index, index, -index, index % 6, 1000 + index, false, true, score > 0 ? score : index * 10, 40 - index, index + 5, index * 31);

    internal static List<PlacementRecord> Moves(int count) => Enumerable.Range(1, count).Select(i => Move(i)).ToList();

    internal static Group Sample(int moves = 3)
    {
        var group = Group.New(GroupId, 1_000, Progress())
            .WithMembers(new[] { new GroupMember("steam:1", "Nils", 1_000), new GroupMember("steam:2", "Anna", 1_000) })
            .StartGame(GameA, 77, Progress(), 1_100);
        return group.RecordMoves(Moves(moves), null, Progress(landscaper: moves), 1_200);
    }

    [Fact]
    public void ProgressMergesToTheHigherValueOfEveryEntry()
    {
        var mine = new GroupProgress(
            new Dictionary<string, int> { ["a"] = 2, ["b"] = 0 },
            new Dictionary<int, ChallengeProgress> { [1] = new(2, 5), [2] = new(-1, 0) });
        var theirs = new GroupProgress(
            new Dictionary<string, int> { ["b"] = 1, ["c"] = 2 },
            new Dictionary<int, ChallengeProgress> { [1] = new(1, 9), [3] = new(0, 4) });

        var merged = GroupProgress.Merge(mine, theirs);

        Assert.Equal(new Dictionary<string, int> { ["a"] = 2, ["b"] = 1, ["c"] = 2 }, merged.Rewards);
        Assert.Equal(new ChallengeProgress(2, 9), merged.Challenges[1]);
        Assert.Equal(new ChallengeProgress(-1, 0), merged.Challenges[2]);
        Assert.Equal(new ChallengeProgress(0, 4), merged.Challenges[3]);
        Assert.Equal(2, merged.UnlockedRewards);
        Assert.Equal(merged, GroupProgress.Merge(theirs, mine));
        Assert.Equal(merged.Hash(), GroupProgress.Merge(theirs, mine).Hash());
        Assert.NotEqual(mine.Hash(), merged.Hash());
    }

    [Fact]
    public void ProgressIsCompletedFromTheGamesNewPlayerStateAndLosesUnknownEntries()
    {
        var baseline = new GroupProgress(
            new Dictionary<string, int> { ["known"] = 0, ["other"] = 1 },
            new Dictionary<int, ChallengeProgress> { [1] = new(0, 0) });
        var saved = new GroupProgress(
            new Dictionary<string, int> { ["known"] = 2, ["removed_in_an_update"] = 2 },
            new Dictionary<int, ChallengeProgress> { [9] = new(3, 3) });

        var complete = saved.CompletedFrom(baseline);

        Assert.Equal(new Dictionary<string, int> { ["known"] = 2, ["other"] = 1 }, complete.Rewards);
        Assert.Equal(new[] { 1 }, complete.Challenges.Keys);
    }

    [Theory]
    [InlineData("ok", 3, 0, 0)]
    [InlineData("ok", -1, 0, 0)]
    [InlineData("with space", 0, 0, 0)]
    [InlineData("", 0, 0, 0)]
    [InlineData("ok", 0, 65, 0)]
    [InlineData("ok", 0, -2, 0)]
    [InlineData("ok", 0, 0, -1)]
    public void ImpossibleProgressIsRefused(string reward, int state, int level, int progress) =>
        Assert.Throws<ArgumentException>(() => new GroupProgress(
            new Dictionary<string, int> { [reward] = state },
            new Dictionary<int, ChallengeProgress> { [1] = new(level, progress) }));

    [Fact]
    public void AGameIsOpenUntilItIsFinishedAndThenNeverComesBack()
    {
        var group = Sample(moves: 5);
        Assert.Equal(GameA, group.Open!.Id);
        Assert.Equal(5, group.Open.Length);
        Assert.Equal(50, group.Open.Score);
        Assert.Equal(5, group.Progress.Challenges[5].Progress);

        var finished = group.FinishGame(score: 480, Progress(champion: 1, landscaper: 60), 2_000);
        Assert.Null(finished.Open);
        Assert.Equal(new[] { GameA }, finished.Closed);
        Assert.Equal(1, finished.GamesFinished);
        Assert.Equal(480, finished.BestScore);
        Assert.Equal(1, finished.Progress.Challenges[0].Level);

        // A member who missed the end still has the game open; merging does not bring it back.
        var merged = Group.Merge(finished, group);
        Assert.Null(merged.Open);
        Assert.Equal(1, Group.Merge(group, finished).GamesFinished);
        Assert.Null(Group.Merge(group, finished).Open);
    }

    [Fact]
    public void ContinuingKeepsTheSavedPlacementsUntilTheGameGoesPastThem()
    {
        var group = Sample(moves: 6);
        var continued = group.StartGame(GameA, 77, group.Open!.StartProgress, 3_000);
        Assert.Equal(6, continued.Open!.Length);

        // Placed again up to the third: the six saved ones stay.
        var partway = continued.RecordMoves(Moves(3), null, Progress(), 3_100);
        Assert.Equal(6, partway.Open!.Length);

        // Past them: the longer record takes over.
        var further = partway.RecordMoves(Moves(8), null, Progress(), 3_200);
        Assert.Equal(8, further.Open!.Length);

        // Restoring stopped early and the game went another way: the new record counts.
        var other = Moves(3).Append(Move(99)).ToList();
        Assert.Equal(4, partway.RecordMoves(other, null, Progress(), 3_300).Open!.Length);
    }

    [Fact]
    public void ANewGameDropsTheOpenOneButKeepsWhatItUnlocked()
    {
        var group = Sample(moves: 4).RecordMoves(Moves(4), null, Progress(rewardState: 2), 1_300);
        var fresh = group.StartGame(GameB, 5, group.Progress, 1_400);

        Assert.Equal(GameB, fresh.Open!.Id);
        Assert.Equal(0, fresh.Open.Length);
        Assert.Contains(GameA, fresh.Closed);
        Assert.Equal(2, fresh.Progress.Rewards["reward_bear"]);
        Assert.Equal(group.DiscardOpenGame().Closed, new[] { GameA });
    }

    [Fact]
    public void MergingKeepsTheLongerOpenGameAndEveryMember()
    {
        var host = Sample(moves: 3);
        var guest = Sample(moves: 7).WithMembers(new[] { new GroupMember("steam:3", "Dora", 1_500) });

        foreach (var merged in new[] { Group.Merge(host, guest), Group.Merge(guest, host) })
        {
            Assert.Equal(7, merged.Open!.Length);
            Assert.Equal(new[] { "steam:1", "steam:2", "steam:3" }, merged.Members.Select(m => m.Key).OrderBy(k => k));
            Assert.Equal(7, merged.Progress.Challenges[5].Progress);
            Assert.Equal("Anna, Dora, Nils", merged.Name());
        }
    }

    [Fact]
    public void OfTwoDifferentOpenGamesTheNewerStaysAndTheOtherIsDropped()
    {
        var older = Sample(moves: 3);
        var newer = Sample(moves: 1).StartGame(GameB, 9, Progress(), 5_000).RecordMoves(Moves(2), null, Progress(), 5_100);

        var merged = Group.Merge(older, newer);
        Assert.Equal(GameB, merged.Open!.Id);
        Assert.Contains(GameA, merged.Closed);

        // Merges settle: the dropped game does not come back from the older copy.
        Assert.Equal(GameB, Group.Merge(merged, older).Open!.Id);
        Assert.Equal(GroupCodec.EncodeFile(merged), GroupCodec.EncodeFile(Group.Merge(merged, older)));
        Assert.Equal(GroupCodec.EncodeFile(merged), GroupCodec.EncodeFile(Group.Merge(merged, merged)));
    }

    [Fact]
    public void AGuestOnlySendsACopyThatAddsSomething()
    {
        var host = Sample(moves: 5);
        var offered = host.Summary();

        Assert.True(Group.AddsNothing(offered, Sample(moves: 3)));
        Assert.False(Group.AddsNothing(offered, Sample(moves: 6)));
        Assert.False(Group.AddsNothing(offered, Sample(moves: 5).RecordMoves(Moves(5), null, Progress(champion: 2), 1_300)));
        Assert.False(Group.AddsNothing(offered, Sample(moves: 5).WithMembers(new[] { new GroupMember("steam:9", "Ben", 1_000) })));
        Assert.True(Group.AddsNothing(offered, host));
    }

    [Fact]
    public void GroupFilesKeepEverything()
    {
        var group = Sample(moves: 4).FinishGame(300, Progress(1, 9, 2), 2_000).StartGame(GameB, -12, Progress(1, 9, 2), 2_100)
            .RecordMoves(Moves(2), null, Progress(1, 11, 2), 2_200);

        var file = GroupCodec.EncodeFile(group);
        Assert.True(GroupCodec.TryDecodeFile(file, out var read));
        Assert.Equal(file, GroupCodec.EncodeFile(read!));
        Assert.Equal(2, read!.Open!.Moves.Count);
        Assert.Equal(-12, read.Open.Seed);
        Assert.Equal(new[] { GameA }, read.Closed);
        Assert.Equal(300, read.BestScore);
    }

    [Fact]
    public void DamagedGroupFilesAreRefused()
    {
        var file = GroupCodec.EncodeFile(Sample());
        for (var i = 0; i < file.Length; i++)
        {
            var damaged = (byte[])file.Clone();
            damaged[i] ^= 0x20;
            Assert.False(GroupCodec.TryDecodeFile(damaged, out _), $"flipped byte {i} was accepted");
        }

        Assert.False(GroupCodec.TryDecodeFile(file.Take(file.Length - 1).ToArray(), out _));
        Assert.False(GroupCodec.TryDecodeFile(file.Concat(new byte[] { 0 }).ToArray(), out _));
        Assert.False(GroupCodec.TryDecodeFile(Array.Empty<byte>(), out _));
        Assert.False(GroupCodec.TryDecodeFile(null, out _));
    }

    [Fact]
    public void NetworkDocumentsRoundTrip()
    {
        var group = Sample(moves: 3);

        Assert.True(GroupCodec.TryDecodeOffer(GroupCodec.EncodeOffer(new GroupOffer(4, GroupPlan.Continue, group.Summary())), out var offer));
        Assert.Equal(4, offer!.Number);
        Assert.Equal(GroupPlan.Continue, offer.Plan);
        Assert.Equal(3, offer.Group!.Open!.Length);
        Assert.False(offer.Group.Open.HasMoves);

        Assert.True(GroupCodec.TryDecodeOffer(GroupCodec.EncodeOffer(new GroupOffer(0, GroupPlan.NewGroup, null)), out var empty));
        Assert.Null(empty!.Group);

        Assert.True(GroupCodec.TryDecodeCopy(GroupCodec.EncodeCopy(9, group), out var number, out var copy));
        Assert.Equal(9, number);
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(copy!));

        foreach (var unlocks in new[] { UnlockTiming.AtOnce, UnlockTiming.NextGame })
        {
            var start = new GroupStart(group.Summary(), GameA, Progress(2), 3, unlocks);
            Assert.True(GroupCodec.TryDecodeStart(GroupCodec.EncodeStart(start), out var readStart));
            Assert.Equal(GameA, readStart!.GameId);
            Assert.Equal(3, readStart.MovesToRestore);
            Assert.Equal(Progress(2), readStart.StartProgress);
            Assert.Equal(unlocks, readStart.Unlocks);
        }

        Assert.True(GroupCodec.TryDecodeMembers(GroupCodec.EncodeMembers(group.Members), out var members));
        Assert.Equal(group.Members.Select(m => m.Key), members!.Select(m => m.Key));
    }

    [Fact]
    public void ASummaryCannotPassForAFullCopy()
    {
        // The open game's placements are missing: a guest's "copy" like this is malformed.
        var summaryAsCopy = GroupCodec.EncodeCopy(1, Sample(moves: 3).Summary());
        Assert.False(GroupCodec.TryDecodeCopy(summaryAsCopy, out _, out _));
    }

    [Fact]
    public void RandomAndDamagedDocumentsNeverThrow()
    {
        var random = new Random(4711);
        var samples = new[]
        {
            GroupCodec.EncodeFile(Sample(5)),
            GroupCodec.EncodeCopy(2, Sample(5)),
            GroupCodec.EncodeOffer(new GroupOffer(1, GroupPlan.NewGame, Sample(5))),
            GroupCodec.EncodeStart(new GroupStart(Sample(2), GameB, Progress(), 2, UnlockTiming.NextGame)),
            GroupCodec.EncodeMembers(Sample().Members),
        };

        for (var i = 0; i < 20_000; i++)
        {
            byte[] data;
            if (i % 4 == 0)
            {
                data = new byte[random.Next(0, 300)];
                random.NextBytes(data);
            }
            else
            {
                data = (byte[])samples[random.Next(samples.Length)].Clone();
                for (var flips = random.Next(1, 4); flips > 0; flips--)
                {
                    data[random.Next(data.Length)] = (byte)random.Next(256);
                }

                if (random.Next(3) == 0)
                {
                    data = data.Take(random.Next(data.Length)).ToArray();
                }
            }

            GroupCodec.TryDecodeFile(data, out _);
            GroupCodec.TryDecodeCopy(data, out _, out _);
            GroupCodec.TryDecodeOffer(data, out _);
            GroupCodec.TryDecodeStart(data, out _);
            GroupCodec.TryDecodeMembers(data, out _);
        }
    }

    [Fact]
    public void TheGroupWithTheMostPlayersPresentIsSuggested()
    {
        var nilsAnnaBen = Group.New(new Guid("00000000-0000-0000-0000-000000000001"), 1, Progress())
            .WithMembers(new[] { Member("n", 10), Member("a", 10), Member("b", 10) });
        var nilsAnna = Group.New(new Guid("00000000-0000-0000-0000-000000000002"), 1, Progress())
            .WithMembers(new[] { Member("n", 50), Member("a", 50) });
        var nilsCarl = Group.New(new Guid("00000000-0000-0000-0000-000000000003"), 1, Progress())
            .WithMembers(new[] { Member("n", 90), Member("c", 90) });
        var groups = new[] { nilsAnna, nilsAnnaBen, nilsCarl };

        Assert.Equal(nilsAnnaBen.Id, GroupChooser.Suggest(groups, new[] { "n", "a", "b" }, "n")!.Id);
        Assert.Equal(nilsAnna.Id, GroupChooser.Suggest(groups, new[] { "n", "a" }, "n")!.Id);
        Assert.Equal(nilsAnnaBen.Id, GroupChooser.Suggest(groups, new[] { "n", "b", "d" }, "n")!.Id);
        Assert.Null(GroupChooser.Suggest(groups, new[] { "n", "d" }, "n"));
        Assert.Equal(nilsCarl.Id, GroupChooser.Suggest(groups, new[] { "n" }, "n")!.Id);
        Assert.Equal(new[] { nilsAnnaBen.Id, nilsAnna.Id, nilsCarl.Id }, GroupChooser.Rank(groups, new[] { "n", "a", "b" }).Select(g => g.Id));
    }

    [Fact]
    public void DocumentsTravelInPartsAndOnlyInOrder()
    {
        var document = GroupCodec.EncodeFile(Sample(moves: 60));
        var parts = DocumentAssembler.Split(DocumentKind.GroupCopy, document);
        Assert.True(parts.Count > 3);
        Assert.All(parts, p => Assert.True(MessageCodec.Encode(p).Length <= MessageCodec.MaxPacketSize));

        var assembler = new DocumentAssembler();
        byte[]? whole = null;
        foreach (var part in parts)
        {
            Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(part), out var decoded));
            Assert.True(assembler.TryAdd((DocumentPartMessage)decoded!, out whole));
        }

        Assert.Equal(document, whole);

        var skipping = new DocumentAssembler();
        Assert.True(skipping.TryAdd(parts[0], out _));
        Assert.False(skipping.TryAdd(parts[2], out _));
        Assert.False(new DocumentAssembler().TryAdd(parts[1], out _));

        // Part 0 starts the document anew.
        var restarted = new DocumentAssembler();
        Assert.True(restarted.TryAdd(parts[0], out _));
        Assert.True(restarted.TryAdd(parts[1], out _));
        foreach (var part in parts)
        {
            Assert.True(restarted.TryAdd(part, out whole));
        }

        Assert.Equal(document, whole);
    }

    private static GroupMember Member(string key, long lastPlayed) => new(key, key.ToUpperInvariant(), lastPlayed);
}
