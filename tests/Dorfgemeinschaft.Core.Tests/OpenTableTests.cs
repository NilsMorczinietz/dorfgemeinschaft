using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Groups;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Open tables: lobby data is read strictly, and only members and invited friends sit down.</summary>
public class OpenTableTests
{
    private static readonly Guid GroupId = new("22222222-3333-4444-5555-666666666666");

    [Fact]
    public void WhatTheHostWritesIsReadBack()
    {
        Assert.True(OpenTable.TryRead("0.1.0", "0.1.0", OpenTable.GroupValue(GroupId), OpenTable.PlayersValue(2), 4, out var group, out var players));
        Assert.Equal(GroupId, group);
        Assert.Equal(2, players);
    }

    [Theory]
    [InlineData("0.2.0", "22222222333344445555666666666666", "2")]       // another version
    [InlineData("", "22222222333344445555666666666666", "2")]            // not a table of the mod
    [InlineData("0.1.0", "", "2")]                                       // no group
    [InlineData("0.1.0", "00000000000000000000000000000000", "2")]       // empty group
    [InlineData("0.1.0", "22222222-3333-4444-5555-666666666666", "2")]   // other spelling
    [InlineData("0.1.0", "2222222233334444555566666666666g", "2")]       // not hex
    [InlineData("0.1.0", "22222222333344445555666666666666", "0")]       // nobody there
    [InlineData("0.1.0", "22222222333344445555666666666666", "5")]       // more than seats
    [InlineData("0.1.0", "22222222333344445555666666666666", "-1")]
    [InlineData("0.1.0", "22222222333344445555666666666666", " 2")]
    [InlineData("0.1.0", "22222222333344445555666666666666", "002")]
    [InlineData("0.1.0", "22222222333344445555666666666666", "")]
    public void AnythingElseIsNoOpenTable(string version, string group, string players) =>
        Assert.False(OpenTable.TryRead(version, "0.1.0", group, players, 4, out _, out _));

    [Fact]
    public void NullsAreNoOpenTable() =>
        Assert.False(OpenTable.TryRead(null, "0.1.0", null, null, 4, out _, out _));

    [Fact]
    public void MembersAndTheHostsFriendsAreLetIn()
    {
        var group = Group.New(GroupId, 1_000, GroupProgress.Empty, "Abendrunde")
            .WithMembers(new[] { new GroupMember("steam:1", "Mara", 1_000), new GroupMember("steam:2", "Tim", 1_000) });
        var friends = new HashSet<string> { "steam:3" };

        Assert.Equal(Admission.Admitted, OpenTable.Admits("steam:2", group, friends.Contains));
        Assert.Equal(Admission.Admitted, OpenTable.Admits("steam:3", group, friends.Contains));
        Assert.Equal(Admission.NotInvited, OpenTable.Admits("steam:4", group, friends.Contains));

        // A new group has no members yet: only the host's friends.
        Assert.Equal(Admission.Admitted, OpenTable.Admits("steam:3", null, friends.Contains));
        Assert.Equal(Admission.NotInvited, OpenTable.Admits("steam:1", null, friends.Contains));
    }

    [Fact]
    public void ARemovedPlayerStaysOutEvenAsTheHostsFriendUntilLetInAgain()
    {
        var group = Group.New(GroupId, 1_000, GroupProgress.Empty, "Abendrunde")
            .WithMembers(new[] { new GroupMember("steam:1", "Mara", 1_000), new GroupMember("steam:2", "Tim", 1_000) });
        var friends = new HashSet<string> { "steam:2", "steam:3" };

        var removed = group.Remove("steam:2", "Tim", 2_000);
        Assert.Equal(Admission.Removed, OpenTable.Admits("steam:2", removed, friends.Contains));

        // A friend who never sat down can be kept out too (named as at the table).
        var stranger = removed.Remove("steam:3", "Dora", 2_000);
        Assert.Equal(Admission.Removed, OpenTable.Admits("steam:3", stranger, friends.Contains));
        Assert.DoesNotContain(stranger.ActiveMembers, m => m.Key == "steam:3");

        Assert.Equal(Admission.Admitted, OpenTable.Admits("steam:2", stranger.Readmit("steam:2", 3_000), friends.Contains));
    }
}
