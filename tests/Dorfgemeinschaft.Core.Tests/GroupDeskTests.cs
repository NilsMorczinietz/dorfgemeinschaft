using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Recording;
using Xunit;
using static Dorfgemeinschaft.Core.Tests.GroupTests;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>The groups of several computers through a few evenings of play, without network or game.</summary>
public class GroupDeskTests
{
    private static GroupMember Player(string name, long now) => new("name:" + name.ToLowerInvariant(), name, now);

    private static GroupDesk Desk(string name, params Group[] groups) => new(groups, "name:" + name.ToLowerInvariant());

    private static string[] Keys(params string[] names) => names.Select(n => "name:" + n.ToLowerInvariant()).ToArray();

    /// <summary>One evening: the host starts, the guests follow, everyone saves the same placements and progress.</summary>
    private static void PlayEvening(GroupDesk host, GroupDesk[] guests, string[] names, int moves, GroupProgress reached, long now, bool finish = false)
    {
        Assert.Equal(guests.Length + 1, names.Length);
        var begun = host.BeginAsHost(500, names.Select(n => Player(n, now)).ToList(), now);
        foreach (var guest in guests)
        {
            guest.BeginAsGuest(begun.Start, host.OwnKey, begun.Seed, now);
        }

        var placements = begun.Restore.Concat(Enumerable.Range(begun.Restore.Count + 1, moves).Select(i => Move(i))).ToList();
        foreach (var desk in guests.Append(host))
        {
            desk.Progressed(placements, null, reached, now + 10);
            if (finish)
            {
                desk.Finished(900, reached, now + 20);
            }
        }
    }

    [Fact]
    public void AGroupContinuesWithAnotherMemberAndTakesInTheNewcomer()
    {
        // Evening one: Anna hosts, Ben and Carl join, eight tiles, then they stop.
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        var carl = Desk("Carl");
        Assert.Equal(GroupPlan.NewGroup, anna.Plan);
        PlayEvening(anna, new[] { ben, carl }, new[] { "Anna", "Ben", "Carl" }, 8, Progress(champion: 1), 1_000);
        var groupId = anna.Current!.Id;
        foreach (var desk in new[] { anna, ben, carl })
        {
            Assert.Equal(groupId, desk.Current!.Id);
            Assert.Equal(8, desk.Current.Open!.Moves.Count);
            Assert.Equal(1, desk.Current.Progress.Challenges[0].Level);
            Assert.Equal(new[] { "Anna", "Ben", "Carl" }, desk.Current.Name().Split(new[] { ", " }, StringSplitOptions.None));
        }

        // Evening two: Ben cannot come, Dora can. Anna's lobby suggests the group because Carl is a member.
        var dora = Desk("Dora");
        var annaNext = Desk("Anna", anna.TakeChanged().ToArray());
        var carlNext = Desk("Carl", carl.TakeChanged().ToArray());
        annaNext.Suggest(Keys("Anna", "Carl", "Dora"));
        Assert.Equal(groupId, annaNext.Selected!.Id);
        Assert.Equal(GroupPlan.Continue, annaNext.Plan);
        var offer = new GroupOffer(1, annaNext.Plan, annaNext.Selected.Summary());
        Assert.Null(carlNext.CopyFor(offer, annaNext.OwnKey));
        Assert.Null(dora.CopyFor(offer, annaNext.OwnKey));

        PlayEvening(annaNext, new[] { carlNext, dora }, new[] { "Anna", "Carl", "Dora" }, 5, Progress(champion: 2), 5_000);
        foreach (var desk in new[] { annaNext, carlNext, dora })
        {
            Assert.Equal(13, desk.Current!.Open!.Moves.Count);
            Assert.True(desk.Current.IsMember("name:dora"));
            Assert.Equal(2, desk.Current.Progress.Challenges[0].Level);
        }
    }

    [Fact]
    public void AContinuedGameRestoresTheSavedPlacementsWithTheProgressItStartedWith()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 6, Progress(champion: 3, rewardState: 2), 1_000);
        var firstStart = anna.Current!.Open!.StartProgress;

        var again = Desk("Anna", anna.TakeChanged().ToArray());
        again.Suggest(Keys("Anna", "Ben"));
        var begun = again.BeginAsHost(12345, new[] { Player("Anna", 2_000), Player("Ben", 2_000) }, 2_000);
        Assert.Equal(500, begun.Seed);
        Assert.Equal(6, begun.Restore.Count);
        Assert.Equal(6, begun.Start.MovesToRestore);

        // The same set-up as the first time, not what the game reached meanwhile: placed again the same way.
        Assert.Equal(firstStart, begun.Start.StartProgress);
        Assert.Equal(3, begun.Start.Group.Progress.Challenges[0].Level);
    }

    /// <summary>The group as files before version 8 had it: no host noted.</summary>
    private static Group Unhosted(Group group) => group.WithHost(string.Empty);

    [Fact]
    public void AGuestCopyWithTheLongerGameIsTakenInAndContinued()
    {
        // A group from before hosts were noted: Dora played on with Carl while Anna was away.
        var anna = Desk("Anna");
        var carl = Desk("Carl");
        var dora = Desk("Dora");
        PlayEvening(anna, new[] { carl, dora }, new[] { "Anna", "Carl", "Dora" }, 4, Progress(), 1_000);
        var annaCopy = Unhosted(anna.TakeChanged().Single());
        var carlHosts = Desk("Carl", Unhosted(carl.TakeChanged().Single()));
        var doraCopy = Desk("Dora", Unhosted(dora.TakeChanged().Single()));
        carlHosts.Suggest(Keys("Carl", "Dora"));
        PlayEvening(carlHosts, new[] { doraCopy }, new[] { "Carl", "Dora" }, 6, Progress(landscaper: 40), 3_000);
        Assert.Equal("name:carl", doraCopy.Current!.Host);

        // Now Carl's, Dora's copy goes to no other table; saved by an older version, it would.
        var annaFirst = Desk("Anna", annaCopy);
        annaFirst.Suggest(Keys("Anna", "Dora"));
        Assert.Null(doraCopy.CopyFor(new GroupOffer(2, annaFirst.Plan, annaFirst.Selected!.Summary()), annaFirst.OwnKey));
        doraCopy = Desk("Dora", Unhosted(doraCopy.TakeChanged().Single()));

        // Anna's copy names no host yet, so she may open it too: she takes in Dora's longer game, not Carl as host.
        var annaHosts = Desk("Anna", annaCopy);
        annaHosts.Suggest(Keys("Anna", "Dora"));
        var offer = new GroupOffer(3, annaHosts.Plan, annaHosts.Selected!.Summary());
        var sent = doraCopy.CopyFor(offer, annaHosts.OwnKey);
        Assert.NotNull(sent);
        Assert.True(annaHosts.TakeCopy("name:dora", sent!, 10_000));
        Assert.False(annaHosts.TakeCopy("name:dora", sent!, 10_000));
        Assert.Equal(string.Empty, annaHosts.Selected!.Host);

        var begun = annaHosts.BeginAsHost(1, new[] { Player("Anna", 4_000), Player("Dora", 4_000) }, 4_000);
        Assert.Equal(10, begun.Restore.Count);
        Assert.Equal(40, begun.Start.Group.Progress.Challenges[5].Progress);
        Assert.Equal("name:anna", begun.Start.Group.Host);

        // Dora's copy follows the host's start.
        doraCopy.BeginAsGuest(begun.Start, annaHosts.OwnKey, begun.Seed, 4_000);
        Assert.Equal("name:anna", doraCopy.Current!.Host);
    }

    [Fact]
    public void AMemberTheHostDoesNotKnowYetBringsTheGameTheyPlayedOn()
    {
        // A group from before hosts were noted: Anna, Ben and Carl play; then Carl and Dora play on without Anna; then Anna hosts Dora.
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        var carl = Desk("Carl");
        PlayEvening(anna, new[] { ben, carl }, new[] { "Anna", "Ben", "Carl" }, 8, Progress(), 1_000);
        anna = Desk("Anna", Unhosted(anna.TakeChanged().Single()));
        carl = Desk("Carl", Unhosted(carl.TakeChanged().Single()));
        var dora = Desk("Dora");
        Assert.True(carl.Choose(carl.Groups.Single()));
        PlayEvening(carl, new[] { dora }, new[] { "Carl", "Dora" }, 8, Progress(champion: 2), 2_000);
        dora = Desk("Dora", Unhosted(dora.TakeChanged().Single()));

        anna.Suggest(Keys("Anna", "Ben", "Dora"));
        Assert.False(anna.Selected!.IsMember("name:dora"));
        var copy = dora.CopyFor(new GroupOffer(1, anna.Plan, anna.Selected.Summary()), anna.OwnKey);
        Assert.True(anna.TakeCopy("name:dora", copy!, 10_000));
        Assert.Equal(16, anna.Selected!.Open!.Moves.Count);
        Assert.True(anna.Selected.IsMember("name:dora"));
    }

    [Fact]
    public void ANewGroupIsItsFoundersAndEveryCopySaysSo()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 3, Progress(), 1_000);
        Assert.Equal("name:anna", anna.Current!.Host);
        Assert.Equal("name:anna", ben.Current!.Host);

        // Saved and read again, the host stays.
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(ben.Current), out var read));
        Assert.Equal("name:anna", read!.Host);
    }

    [Fact]
    public void OnlyTheHostOpensATableWithTheGroup()
    {
        // Anna's group; Ben has a copy. After the game Ben can neither choose it, nor get it suggested, nor step to it.
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 5, Progress(), 1_000);
        var annas = Desk("Ben", ben.TakeChanged().ToArray()).Groups.Single();
        var benAlone = Desk("Ben", annas);

        Assert.False(annas.MayHost("name:ben"));
        Assert.True(annas.MayHost("name:anna"));
        Assert.Empty(benAlone.Hostable);
        Assert.False(benAlone.Choose(annas));
        Assert.Null(benAlone.Selected);
        benAlone.Suggest(Keys("Ben", "Anna"));
        Assert.Null(benAlone.Selected);
        benAlone.SelectNext(Keys("Ben"));
        Assert.Null(benAlone.Selected);
        Assert.Equal(GroupPlan.NewGroup, benAlone.Plan);

        // Ben's own table is a new group of his own; Anna's stays as it was.
        var begun = benAlone.BeginAsHost(7, new[] { Player("Ben", 2_000) }, 2_000);
        Assert.NotEqual(annas.Id, begun.Start.Group.Id);
        Assert.Equal("name:ben", begun.Start.Group.Host);
        Assert.Equal(5, benAlone.Find(annas.Id)!.Open!.Moves.Count);

        // A removed host cannot open it either.
        Assert.False(annas.Remove("name:anna", "Anna", 3_000).MayHost("name:anna"));
    }

    [Fact]
    public void AGuestsCopyCannotMakeAnyoneElseTheHost()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 4, Progress(), 1_000);
        var again = Desk("Anna", anna.TakeChanged().ToArray());
        again.Suggest(Keys("Anna", "Ben"));

        // Ben sends a longer copy that names him as the host.
        var forged = ben.Current!.RecordMoves(Enumerable.Range(1, 9).Select(i => Move(i)).ToList(), null, Progress(champion: 1), 1_500).WithHost("name:ben");
        Assert.True(again.TakeCopy("name:ben", forged, 10_000));
        Assert.Equal(9, again.Selected!.Open!.Moves.Count);
        Assert.Equal("name:anna", again.Selected.Host);
    }

    [Fact]
    public void AMembersForgedCopyCannotLockAnyoneOutDropTheOpenGameOrPinTheTitle()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 4, Progress(), 1_000);
        var again = Desk("Anna", anna.TakeChanged().ToArray());
        again.Suggest(Keys("Anna", "Ben"));
        var hosts = again.Selected!;

        // Ben's forged copy: everyone else removed for good, the open game closed, a title from the far future.
        var mine = ben.Current!;
        var forged = new Group(mine.Id, 0, long.MaxValue / 2,
            mine.Members.Select(m => new GroupMember(m.Key, "Mallory", long.MaxValue / 2, removed: m.Key != "name:ben", revision: int.MaxValue))
                .Concat(Enumerable.Range(0, 40).Select(i => new GroupMember("name:x" + i, "X", long.MaxValue / 2, removed: true, revision: int.MaxValue))),
            Progress(champion: 5), null, mine.Closed.Append(mine.Open!.Id), 99, 99_999, "Forged", mine.History, long.MaxValue, "name:ben");
        again.TakeCopy("name:ben", forged, 10_000);

        var after = again.Selected!;
        Assert.True(after.MayHost("name:anna"));
        Assert.Equal("name:anna", after.Host);
        Assert.True(after.IsMember("name:ben"));
        Assert.Equal(hosts.Members.Select(m => (m.Key, m.Name, m.Removed, m.Revision)), after.Members.Select(m => (m.Key, m.Name, m.Removed, m.Revision)));
        Assert.Equal(hosts.Open!.Id, after.Open!.Id);
        Assert.DoesNotContain(hosts.Open.Id, after.Closed);
        Assert.Equal(hosts.Title, after.Title);
        Assert.Equal(GroupPlan.Continue, again.Plan);

        // The host still removes and lets in again.
        Assert.True(again.ChangeMember(after.Id, "name:ben", "Ben", removed: true, 20_000));
        Assert.True(again.ChangeMember(after.Id, "name:ben", "Ben", removed: false, 21_000));
    }

    [Fact]
    public void ACopyThatOnlyClaimsMembershipOfAHostedGroupIsIgnored()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 3, Progress(), 1_000);
        anna.Suggest(Keys("Anna", "Eve"));
        anna.SelectNext(Keys("Anna", "Eve"));
        var longer = ben.Current!.RecordMoves(Moves(9), null, Progress(champion: 5), 2_000).WithMembers(new[] { Player("Eve", 2_000) });
        Assert.True(longer.IsMember("name:eve"));
        Assert.False(anna.TakeCopy("name:eve", longer, 10_000));
        Assert.Equal(3, anna.Selected!.Open!.Moves.Count);
    }

    [Fact]
    public void AnotherTableNeitherGetsTheCopyOfSomebodyElsesGroupNorRewritesIt()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 4, Progress(), 1_000);
        var annas = ben.Current!;

        // Eve knows the group's id (her friend Anna's table showed it) and offers it as hers.
        var eves = new Group(annas.Id, 1, 1, new[] { new GroupMember("name:ben", "Ben", 1, removed: true, revision: int.MaxValue) }, Progress(champion: 9),
            null, annas.Closed.Append(annas.Open!.Id), 0, 0, "Eve's", null, 0, "name:eve");
        Assert.Null(ben.CopyFor(new GroupOffer(1, GroupPlan.NewGame, eves.Summary()), "name:eve"));
        Assert.Null(ben.CopyFor(new GroupOffer(1, GroupPlan.NewGame, eves.Summary().WithHost("name:anna")), "name:eve"));

        // Her start changes nothing in Ben's copy, also when it claims Anna as the host.
        var start = new GroupStart(eves.Summary(), Guid.NewGuid(), Progress(), 0, UnlockTiming.AtOnce);
        Assert.False(ben.BeginAsGuest(start, "name:eve", 5, 2_000));
        Assert.False(ben.BeginAsGuest(new GroupStart(eves.Summary().WithHost("name:anna"), Guid.NewGuid(), Progress(), 0, UnlockTiming.AtOnce), "name:eve", 5, 2_000));
        Assert.False(ben.BeginAsGuest(start, null, 5, 2_000));
        Assert.Null(ben.Current);
        var kept = ben.Find(annas.Id)!;
        Assert.Equal("name:anna", kept.Host);
        Assert.True(kept.IsMember("name:ben"));
        Assert.Equal(annas.Open.Id, kept.Open!.Id);

        // Anna's own table is followed as before.
        Assert.True(ben.BeginAsGuest(new GroupStart(annas.Summary(), annas.Open.Id, annas.Open.StartProgress, 4, annas.Open.Unlocks), "name:anna", 500, 3_000));
        Assert.Equal(annas.Id, ben.Current!.Id);
    }

    [Fact]
    public void TheHighestRevisionAndTitleStampDoNotOverflow()
    {
        var group = Group.New(Guid.NewGuid(), 1_000, Progress(), "Abendrunde", "name:anna")
            .WithMembers(new[] { new GroupMember("name:ben", "Ben", 1_000, removed: true, revision: int.MaxValue) });
        var readmitted = group.Readmit("name:ben", 2_000);
        Assert.True(readmitted.IsMember("name:ben"));
        Assert.Equal(int.MaxValue, readmitted.Members.Single(m => m.Key == "name:ben").Revision);

        var stamped = new Group(group.Id, 1_000, 1_000, group.Members, group.Progress, null, Array.Empty<Guid>(), 0, 0, "Alt", null, long.MaxValue, "name:anna");
        Assert.Equal("Neu", stamped.Rename("Neu", 2_000).Title);
    }

    [Fact]
    public void AHostThatIsNoPlayerKeyIsRejected()
    {
        var group = Group.New(Guid.NewGuid(), 1_000, Progress(), "Abendrunde", "name:anna");
        var body = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group));
        var at = body.Length - 4 - "name:anna".Length; // before the group's steps on the heart path
        Assert.Equal("name:anna", System.Text.Encoding.ASCII.GetString(body, at, "name:anna".Length));
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, body), out var read));
        Assert.Equal("name:anna", read!.Host);

        body[at + 4] = (byte)' ';
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, body), out _));
        Assert.Throws<ArgumentException>(() => Group.New(Guid.NewGuid(), 1_000, Progress(), null, "name anna"));
    }

    [Fact]
    public void AGroupFromBeforeHostsBecomesTheGroupOfWhoeverOpensItFirst()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 4, Progress(), 1_000);
        var old = Unhosted(ben.TakeChanged().Single());
        Assert.True(old.MayHost("name:ben"));
        Assert.True(old.MayHost("name:anna"));

        var benHosts = Desk("Ben", old);
        Assert.True(benHosts.Choose(old));
        var begun = benHosts.BeginAsHost(1, new[] { Player("Ben", 2_000) }, 2_000);
        Assert.Equal("name:ben", begun.Start.Group.Host);
        Assert.False(benHosts.Current!.MayHost("name:anna"));
    }

    [Fact]
    public void CopiesOfStrangersAndOfOtherGroupsAreIgnored()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 3, Progress(), 1_000);
        var longer = ben.Current!.RecordMoves(Moves(9), null, Progress(champion: 5), 2_000);

        anna.Suggest(Keys("Anna", "Eve"));
        Assert.Null(anna.Selected);
        anna.SelectNext(Keys("Anna", "Eve"));
        Assert.Equal(longer.Id, anna.Selected!.Id);
        Assert.False(anna.TakeCopy("name:eve", longer, 10_000));
        Assert.False(anna.TakeCopy(null, longer, 10_000));
        Assert.False(anna.TakeCopy("name:ben", Sample(), 10_000));
        Assert.Equal(3, anna.Selected.Open!.Moves.Count);
        Assert.True(anna.TakeCopy("name:ben", longer, 10_000));
        Assert.Equal(9, anna.Selected.Open!.Moves.Count);
    }

    [Fact]
    public void TheHostStepsThroughTheGroupsAndANewOneAndKeepsTheChoice()
    {
        var older = Sample(moves: 2);
        var newer = Group.New(Guid.NewGuid(), 9_000, Progress()).WithMembers(new[] { new GroupMember("name:nils", "Nils", 9_000) });
        var desk = new GroupDesk(new[] { older, newer }, "name:nils");
        Assert.Equal(new[] { newer.Id, older.Id }, desk.Groups.Select(g => g.Id));

        var present = new[] { "name:nils", "steam:2" };
        Assert.True(desk.Suggest(present));
        Assert.Equal(older.Id, desk.Selected!.Id);
        // Both have one player present; the more recent comes first, a new group last.
        desk.SelectNext(present);
        Assert.Null(desk.Selected);
        Assert.Equal(GroupPlan.NewGroup, desk.Plan);
        desk.SelectNext(present);
        Assert.Equal(newer.Id, desk.Selected!.Id);
        desk.SelectNext(present);
        Assert.Equal(older.Id, desk.Selected!.Id);

        // Chosen by hand: somebody joining does not change it.
        Assert.False(desk.Suggest(new[] { "name:nils" }));
        Assert.Equal(older.Id, desk.Selected!.Id);
    }

    [Fact]
    public void ANewGameInsteadOfTheOpenOneDropsItButKeepsTheProgress()
    {
        var desk = new GroupDesk(new[] { Sample(moves: 4).RecordMoves(Moves(4), null, Progress(champion: 2), 1_300) }, "steam:1");
        desk.Suggest(new[] { "steam:1", "steam:2" });
        Assert.Equal(GroupPlan.Continue, desk.Plan);
        desk.NewGameWanted = true;
        Assert.Equal(GroupPlan.NewGame, desk.Plan);

        var begun = desk.BeginAsHost(31, new[] { new GroupMember("steam:1", "Nils", 2_000) }, 2_000);
        Assert.Empty(begun.Restore);
        Assert.Equal(31, begun.Seed);
        Assert.Equal(2, begun.Start.StartProgress.Challenges[0].Level);
        Assert.Contains(Sample().Open!.Id, desk.Current!.Closed);
        Assert.False(desk.NewGameWanted);
    }

    [Fact]
    public void AFinishedGameNeverComesBackFromAnOlderCopy()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 5, Progress(champion: 1), 1_000);
        var staleCopy = ben.Current!;

        // Anna played the game to its end; Ben's copy still has it open.
        anna.Finished(900, Progress(champion: 4), 1_500);
        Assert.Null(anna.Current!.Open);
        Assert.Equal(1, anna.Current.GamesFinished);
        Assert.Equal(900, anna.Current.BestScore);

        anna.Suggest(Keys("Anna", "Ben"));
        Assert.Equal(GroupPlan.NewGame, anna.Plan);
        Assert.Null(Desk("Ben", staleCopy).CopyFor(new GroupOffer(1, anna.Plan, anna.Selected!.Summary()), anna.OwnKey));
        Assert.False(anna.TakeCopy("name:ben", staleCopy, 10_000));
        Assert.Equal(GroupPlan.NewGame, anna.Plan);

        // And a guest who still has it open drops it when the host's start arrives.
        var begun = anna.BeginAsHost(8, new[] { Player("Anna", 2_000), Player("Ben", 2_000) }, 2_000);
        var benAgain = Desk("Ben", staleCopy);
        benAgain.BeginAsGuest(begun.Start, anna.OwnKey, begun.Seed, 2_000);
        Assert.Equal(begun.Start.GameId, benAgain.Current!.Open!.Id);
        Assert.Contains(staleCopy.Open!.Id, benAgain.Current.Closed);
        Assert.Equal(4, benAgain.Current.Progress.Challenges[0].Level);
    }

    [Fact]
    public void EveryCopyRecordsTheHostsBeginningAndEndOfAGameWhateverItsOwnClockSays()
    {
        // Ben's clock is behind: his own copy would note other moments than Anna's.
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        var begun = anna.BeginAsHost(500, new[] { Player("Anna", 1_000), Player("Ben", 1_000) }, 1_000);
        ben.BeginAsGuest(begun.Start, anna.OwnKey, begun.Seed, 640);
        Assert.Equal(1_000, ben.Current!.Open!.Started);
        anna.Progressed(Moves(6), null, Progress(), 1_100);
        ben.Progressed(Moves(6), null, Progress(), 740);

        // Another evening: Ben's copy of the open game has been saved with another beginning (an older file); the host's counts.
        var benLater = Desk("Ben", WithOpenStarted(ben.TakeChanged().Single(), 9));
        var annaLater = Desk("Anna", anna.TakeChanged().ToArray());
        annaLater.Suggest(Keys("Anna", "Ben"));
        Assert.Equal(GroupPlan.Continue, annaLater.Plan);
        var again = annaLater.BeginAsHost(1, new[] { Player("Anna", 5_000), Player("Ben", 5_000) }, 5_000);
        benLater.BeginAsGuest(again.Start, annaLater.OwnKey, again.Seed, 4_640);
        Assert.Equal(1_000, benLater.Current!.Open!.Started);

        // The game ends; the end is the host's moment (sent with the end of the game).
        annaLater.Progressed(Moves(12), null, Progress(), 5_200);
        benLater.Progressed(Moves(12), null, Progress(), 4_840);
        annaLater.Finished(900, Progress(), 5_300);
        benLater.Finished(900, Progress(), 5_300);
        Assert.Equal(GameHistory.Hash(annaLater.Current!.History), GameHistory.Hash(benLater.Current!.History));
        var record = Assert.Single(benLater.Current.History);
        Assert.Equal((1_000L, 5_300L), (record.Started, record.Ended));
    }

    /// <summary>The group with its open game begun at another moment, as another computer may have saved it.</summary>
    private static Group WithOpenStarted(Group group, long started)
    {
        var open = group.Open!;
        return group.StartGame(open.Id, open.Seed, open.StartProgress, started, open.Unlocks, open.Settings, started);
    }

    [Fact]
    public void AGuestWithoutTheSavedPlacementsRecordsItsOwnFromTheRestoredGame()
    {
        var anna = Desk("Anna");
        var ben = Desk("Ben");
        PlayEvening(anna, new[] { ben }, new[] { "Anna", "Ben" }, 4, Progress(), 1_000);
        var again = Desk("Anna", anna.TakeChanged().ToArray());
        again.Suggest(Keys("Anna", "Dora"));
        again.SelectNext(Keys("Anna", "Dora"));
        var begun = again.BeginAsHost(1, new[] { Player("Anna", 2_000), Player("Dora", 2_000) }, 2_000);

        var dora = Desk("Dora");
        dora.BeginAsGuest(begun.Start, again.OwnKey, begun.Seed, 2_000);
        Assert.Equal(0, dora.Current!.Open!.Length);
        Assert.True(dora.Current.Open.HasMoves);
        Assert.Equal(begun.Start.GameId, dora.Current.Open.Id);
        Assert.Equal(500, dora.Current.Open.Seed);

        dora.Progressed(Moves(2), null, Progress(), 2_100);
        Assert.Equal(2, dora.Current!.Open!.Moves.Count);
        Assert.DoesNotContain(begun.Start.GameId, dora.Current.Closed);

        // Saved as a whole file and read back: the guest could host the game itself next time.
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(dora.TakeChanged().Single()), out var read));
        Assert.Equal(2, read!.Open!.Moves.Count);
    }

    [Fact]
    public void TwoFilesOfTheSameGroupAreMerged()
    {
        var shorter = Sample(moves: 2);
        var longer = Sample(moves: 7);
        var desk = new GroupDesk(new[] { shorter, longer }, "steam:1");
        Assert.Single(desk.Groups);
        Assert.Equal(7, desk.Groups[0].Open!.Moves.Count);
        Assert.Empty(desk.TakeChanged());
    }

    [Fact]
    public void OnlyChangedGroupsAreSavedAndEachOnce()
    {
        var desk = Desk("Anna", Sample(moves: 1));
        Assert.Empty(desk.TakeChanged());
        desk.Suggest(Keys("Anna"));
        desk.BeginAsHost(1, new[] { Player("Anna", 3_000) }, 3_000);
        desk.Progressed(new List<PlacementRecord> { Move(1) }, null, Progress(), 3_100);
        Assert.Single(desk.TakeChanged());
        Assert.Empty(desk.TakeChanged());
    }
}
