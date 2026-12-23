using System;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Xunit;
using static Dorfgemeinschaft.Core.Tests.GroupTests;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Who may sit down at a save game's table: removing players, letting them in again, and how copies agree on it.</summary>
public class MembershipTests
{
    private const string Mara = "steam:1";
    private const string Tim = "steam:2";
    private const string Lea = "steam:3";

    private static Group Saved() => Group.New(Guid.NewGuid(), 1_000, GroupProgress.Empty, "Abendrunde")
        .WithMembers(new[] { new GroupMember(Mara, "Mara", 1_000), new GroupMember(Tim, "Tim", 1_000), new GroupMember(Lea, "Lea", 1_000) });

    [Fact]
    public void ARemovedPlayerIsNoLongerAMemberButStaysListed()
    {
        var group = Saved().Remove(Tim, "Tim", 2_000);

        Assert.False(group.IsMember(Tim));
        Assert.True(group.IsRemoved(Tim));
        Assert.Equal(new[] { "Mara", "Lea" }, group.ActiveMembers.Select(m => m.Name));
        Assert.Equal(3, group.Members.Count);
        Assert.Equal("Abendrunde", group.Name());
        Assert.Equal("Lea, Mara", group.MemberNames());

        var back = group.Readmit(Tim, 3_000);
        Assert.True(back.IsMember(Tim));
        Assert.False(back.IsRemoved(Tim));
        Assert.True(back.Members.Single(m => m.Key == Tim).Revision > group.Members.Single(m => m.Key == Tim).Revision);
    }

    [Fact]
    public void RemovingWhatIsRemovedOrLettingInWhoIsInChangesNothing()
    {
        var group = Saved();
        Assert.Same(group, group.Readmit(Tim, 2_000));
        Assert.Same(group, group.Readmit("steam:9", 2_000));
        var removed = group.Remove(Tim, "Tim", 2_000);
        Assert.Same(removed, removed.Remove(Tim, "Tim", 3_000));
        Assert.Throws<ArgumentException>(() => group.Remove("bad key", "X", 2_000));
    }

    [Fact]
    public void CopiesAgreeOnTheLatestChangeWhateverTheOrder()
    {
        var base_ = Saved();
        var removedHere = base_.Remove(Tim, "Tim", 2_000);
        var stale = base_.WithMembers(new[] { new GroupMember(Tim, "Timo", 5_000) });

        // A copy that never heard of the removal does not bring Tim back, in either order; his newer name is kept.
        foreach (var merged in new[] { Group.Merge(removedHere, stale), Group.Merge(stale, removedHere) })
        {
            Assert.True(merged.IsRemoved(Tim));
            Assert.Equal("Timo", merged.Members.Single(m => m.Key == Tim).Name);
        }

        // Let in again later: that wins over the older removal, in either order.
        var letIn = removedHere.Readmit(Tim, 3_000);
        Assert.True(Group.Merge(removedHere, letIn).IsMember(Tim));
        Assert.True(Group.Merge(letIn, removedHere).IsMember(Tim));

        // Two hosts who changed the same player independently, at the same revision: removed wins, so that copies settle.
        var removedThere = base_.Remove(Tim, "Tim", 2_500);
        var readmittedThere = Group.Merge(removedThere, base_).Readmit(Tim, 2_600);
        var alsoRemoved = base_.Remove(Lea, "Lea", 2_000).Remove(Tim, "Tim", 2_100);
        Assert.Equal(
            alsoRemoved.Members.Single(m => m.Key == Tim).Revision,
            readmittedThere.Members.Single(m => m.Key == Tim).Revision);
        Assert.True(Group.Merge(alsoRemoved, readmittedThere).IsRemoved(Tim));
        Assert.True(Group.Merge(readmittedThere, alsoRemoved).IsRemoved(Tim));
    }

    [Fact]
    public void PlayingDoesNotUndoARemoval()
    {
        // A game's players are merged in as members; the removed one stays removed.
        var group = Saved().Remove(Tim, "Tim", 2_000).WithMembers(new[] { new GroupMember(Tim, "Tim", 9_000) });
        Assert.True(group.IsRemoved(Tim));
    }

    [Fact]
    public void ACopyThatKnowsOfARemovalIsWorthSending()
    {
        var hosts = Saved();
        var mine = hosts.Remove(Tim, "Tim", 2_000);
        Assert.False(Group.AddsNothing(hosts.Summary(), mine));
        Assert.True(Group.AddsNothing(mine.Summary(), hosts));
        Assert.True(Group.AddsNothing(mine.Summary(), mine));
    }

    [Fact]
    public void RemovalsSurviveTheFileAndTheNetwork()
    {
        var group = Saved().Remove(Tim, "Tim", 2_000).Remove("steam:7", "Dora", 2_100).Readmit(Tim, 2_200);
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(group), out var read));
        Assert.Equal(group.Members.Select(Describe), read!.Members.Select(Describe));
        Assert.True(GroupCodec.TryDecodeMembers(GroupCodec.EncodeMembers(group.Members), out var sent));
        Assert.Equal(group.Members.Select(Describe), sent!.Select(Describe));

        static string Describe(GroupMember m) => $"{m.Key} {m.Name} {m.LastPlayed} {m.Removed} {m.Revision}";
    }

    [Fact]
    public void FilesFromBeforeRemovalsHaveEveryoneIn()
    {
        var group = Sample(moves: 2);
        var body = GroupTitleTests.Version9BodyOf(group);
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(5, body), out var read));
        Assert.All(read!.Members, m => Assert.False(m.Removed));
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(read));

        // The same bytes as the current version lack the states: refused.
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, GroupTitleTests.WithoutMemberStates(GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group)))), out _));
    }

    [Fact]
    public void ANegativeRevisionIsRefused()
    {
        var group = Saved().Remove(Tim, "Tim", 2_000);
        var body = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group));

        // The first member's state follows the group's header and the member's key, name and last game:
        // "removed", then the revision (little-endian, the last byte the highest).
        var first = group.Members[0];
        var before = new Net.PacketWriter();
        before.WriteBytes(group.Id.ToByteArray());
        before.WriteInt64(group.Created);
        before.WriteInt64(group.LastPlayed);
        before.WriteByte((byte)group.Members.Count);
        before.WriteString(first.Key);
        before.WriteString(first.Name);
        before.WriteInt64(first.LastPlayed);
        var state = before.ToArray().Length;
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, body), out _));
        var hostile = body.ToArray();
        hostile[state + 4] = 0xFF;
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.OldFile(GroupCodec.FileVersion, hostile), out _));
    }

    [Fact]
    public void TheDeskChangesPlayersOfAGroupButNeverItsOwn()
    {
        var group = Saved();
        var desk = new GroupDesk(new[] { group }, Mara);
        Assert.False(desk.ChangeMember(group.Id, Mara, "Mara", removed: true, 2_000));
        Assert.False(desk.ChangeMember(Guid.NewGuid(), Tim, "Tim", removed: true, 2_000));
        Assert.True(desk.ChangeMember(group.Id, Tim, "Tim", removed: true, 2_000));
        Assert.False(desk.ChangeMember(group.Id, Tim, "Tim", removed: true, 2_100));
        Assert.True(desk.Find(group.Id)!.IsRemoved(Tim));
        Assert.Single(desk.TakeChanged());
        Assert.True(desk.ChangeMember(group.Id, Tim, string.Empty, removed: false, 2_200));
        Assert.True(desk.Find(group.Id)!.IsMember(Tim));
    }

    [Fact]
    public void RemovedPlayersDoNotMakeAGroupTheSuggestedOne()
    {
        var withTim = Saved().Remove(Tim, "Tim", 2_000);
        var other = Group.New(Guid.NewGuid(), 500, GroupProgress.Empty, "Ohne").WithMembers(new[] { new GroupMember(Mara, "Mara", 500), new GroupMember(Tim, "Tim", 500) });
        Assert.Equal(other.Id, GroupChooser.Suggest(new[] { withTim, other }, new[] { Mara, Tim }, Mara)!.Id);
    }
}
