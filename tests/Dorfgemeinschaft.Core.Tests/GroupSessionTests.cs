using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Groups in the session: the host's offer, guests' copies, the start data and continued games.</summary>
public partial class SessionTests
{
    private static readonly Guid GameId = new("cccccccc-0000-0000-0000-000000000003");

    private static Table GroupTable(params string[] guests)
    {
        var table = new Table(clientCount: 0);
        foreach (var name in guests)
        {
            table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", name));
        }

        table.Pump();
        return table;
    }

    private static GroupStart StartOf(Group group, int restore = 0) =>
        new(group.Summary(), GameId, group.Open?.StartProgress ?? group.Progress, restore, group.Open?.Unlocks ?? UnlockTiming.AtOnce);

    [Fact]
    public void GuestsSeeTheOfferAndAMemberSendsACopyThatAddsSomethingOnlyOnce()
    {
        var table = GroupTable("Anna", "Ben");
        var hosts = GroupTests.Sample(moves: 3);
        table.Clients[0].CopyProvider = offer => Group.AddsNothing(offer.Group!, GroupTests.Sample(moves: 7)) ? null : GroupTests.Sample(moves: 7);
        table.Clients[1].CopyProvider = _ => null;

        table.Host.OfferGroup(GroupPlan.Continue, hosts);
        Assert.False(table.Host.GroupsSettled);
        table.Pump();

        Assert.True(table.Host.GroupsSettled);
        Assert.All(table.Clients, c => Assert.Equal(GroupPlan.Continue, c.Offer!.Plan));
        Assert.Equal(hosts.Name(), table.Clients[1].Offer!.Group!.Name());
        Assert.True(table.Host.TryTakeCopy(out var copy));
        Assert.Equal(1, copy.Seat);
        Assert.Equal("name:Anna", copy.Key);
        Assert.Equal(7, copy.Group.Open!.Length);
        Assert.False(table.Host.TryTakeCopy(out _));

        // The host merged and offers again: nobody sends anything a second time.
        table.Host.OfferGroup(GroupPlan.Continue, Group.Merge(hosts, copy.Group));
        table.Pump();
        Assert.True(table.Host.GroupsSettled);
        Assert.False(table.Host.TryTakeCopy(out _));
        Assert.Equal(7, table.Clients[0].Offer!.Group!.Open!.Length);
    }

    [Fact]
    public void AGuestsSecondCopyOfTheSameGroupIsIgnored()
    {
        // A modified guest answers every offer with another copy: each one taken in would make a new offer, and the start waits.
        var table = GroupTable("Anna");
        table.Clients[0].CopyProvider = _ => null;
        var raw = table.Network.Connect();
        raw.SendRaw(MessageCodec.Encode(new HelloMessage(Protocol.ProtocolVersion.Current, "0.1.0", "1.2.3.3", "Mallory")));
        table.Pump();

        foreach (var moves in new[] { 5, 6 })
        {
            var number = table.Host.OfferGroup(GroupPlan.Continue, GroupTests.Sample(moves: 3));
            raw.SendRaw(MessageCodec.Encode(new GroupReplyMessage(number, copyFollows: true)));
            foreach (var part in DocumentAssembler.Split(DocumentKind.GroupCopy, GroupCodec.EncodeCopy(number, GroupTests.Sample(moves))))
            {
                raw.SendRaw(MessageCodec.Encode(part));
            }

            table.Pump();
        }

        Assert.True(table.Host.TryTakeCopy(out var copy));
        Assert.Equal(5, copy.Group.Open!.Length);
        Assert.False(table.Host.TryTakeCopy(out _));
        Assert.True(table.Host.GroupsSettled);
    }

    [Fact]
    public void AGuestKnowsTheHostsKeyFromTheConnectionOrElseFromItsName()
    {
        var table = GroupTable("Anna");
        Assert.Equal(SessionIdentity.KeyForName(table.Clients[0].Seats[HostSession.LocalPlayer].Name), table.Clients[0].HostKey);

        var given = new ClientSession(table.Network.Connect(), new Support.FakeGame(), new SessionIdentity("0.1.0", "1.2.3.3", "Ben"), hostKey: "steam:42");
        Assert.Equal("steam:42", given.HostKey);
    }

    [Fact]
    public void AGuestWhoNeverAnswersHoldsUpTheStartOnlyForAWhile()
    {
        var table = GroupTable("Anna");
        var mute = table.Network.Connect();
        mute.SendRaw(MessageCodec.Encode(new HelloMessage(Protocol.ProtocolVersion.Current, "0.1.0", "1.2.3.3", "Mute")));
        table.Pump();

        table.Host.OfferGroup(GroupPlan.NewGroup, null);
        table.Pump();
        Assert.False(table.Host.GroupsSettled);

        table.Now += HostSession.GroupReplyTimeoutMs + 1;
        Assert.True(table.Host.GroupsSettled);
    }

    [Fact]
    public void EveryoneSetsUpTheGameWithTheGroupsProgress()
    {
        var table = GroupTable("Anna", "Ben");
        var group = GroupTests.Sample(moves: 0);
        table.Host.OfferGroup(GroupPlan.NewGame, group);
        table.Pump();

        table.Host.StartGame(500, GameSettings.Classic, StartOf(group), null);
        table.Pump(rounds: 30);

        Assert.Equal(HostState.Playing, table.Host.State);
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Playing, c.State));
        Assert.All(table.ClientGames.Append(table.HostGame), g => Assert.Equal(GameId, g.LastStart!.GameId));
        Assert.All(table.Clients, c => Assert.Equal(group.Progress, c.Start!.StartProgress));

        table.PlayTurn();
        table.PlayTurn();
        Assert.All(table.Clients, c => Assert.Equal(table.Host.Placements, c.Placements));
    }

    [Fact]
    public void APlayerTakingASeatLaterGetsTheGroupAndEveryoneLearnsTheNewMember()
    {
        var table = GroupTable("Anna", "Ben");
        var group = GroupTests.Sample(moves: 0);
        table.Host.StartGame(500, GameSettings.Classic, StartOf(group), null);
        table.Pump(rounds: 30);
        table.PlayTurn();

        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        var dora = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump(rounds: 60);
        Assert.Equal(GameId, table.ClientGames[2].LastStart!.GameId);
        Assert.Equal("name:Dora", table.Host.KeyOf(dora.PlayerIndex));

        table.Host.UpdateMembers(new[] { new GroupMember("name:Dora", "Dora", 2_000) });
        table.Pump();
        Assert.Contains(table.Clients[1].Start!.Group.Members, m => m.Key == "name:Dora");
        Assert.Contains(dora.Start!.Group.Members, m => m.Key == "name:Dora");
    }

    [Fact]
    public void ANewcomerStillCatchingUpLearnsTheMembersAddedMeanwhile()
    {
        // The host begins the group's game alone; Dora sits down on a new seat while it runs.
        var table = GroupTable();
        table.Host.StartGame(500, GameSettings.Classic, StartOf(GroupTests.Sample(moves: 0)), null);
        table.Pump(rounds: 30);
        table.PlayTurn();
        var dora = table.Join(delay: 3, identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump(rounds: 2);
        Assert.True(dora.IsCatchingUp);

        // The host takes her in as a member while she is still catching up: she gets the list once she is in.
        table.Host.UpdateMembers(new[] { new GroupMember("name:Dora", "Dora", 2_000) });
        table.Pump(rounds: 80);
        Assert.False(dora.IsCatchingUp);
        Assert.Contains(dora.Start!.Group.Members, m => m.Key == "name:Dora");
    }

    [Fact]
    public void AContinuedGameIsPlacedAgainBeforeAnyonesTurn()
    {
        var first = GroupTable("Anna");
        var group = GroupTests.Sample(moves: 0);
        first.Host.StartGame(500, GameSettings.Classic, StartOf(group), null);
        first.Pump(rounds: 30);
        for (var turn = 0; turn < 6; turn++)
        {
            first.PlayTurn();
        }

        var saved = first.Host.Placements.ToList();

        var second = GroupTable("Ben", "Dora");

        // A game that offers each next tile a frame later, so the restoring can be watched halfway.
        second.HostGame.Delay = 1;
        second.Host.StartGame(500, GameSettings.Classic, StartOf(group, saved.Count), saved);
        second.Pump(rounds: 4);
        Assert.False(second.Host.IsLocalTurn);
        Assert.All(second.Clients, c => Assert.False(c.IsLocalTurn));

        second.Pump(rounds: 80);
        Assert.False(second.Host.IsRestoring);
        Assert.Equal(6, second.Host.RestoredMoves);
        Assert.Equal(0, second.Host.RestoreSkipped);
        Assert.True(Group.IsStartOf(saved, second.Host.Placements));
        Assert.All(second.Clients, c => Assert.Equal(6, c.PlacementsApplied));
        Assert.True(second.Host.IsLocalTurn);

        Assert.Equal(0, second.PlayTurn());
        Assert.Equal(1, second.PlayTurn());
        Assert.All(second.ClientGames, g => Assert.Equal(second.HostGame.Placed, g.Placed));
        Assert.Equal(0, second.Host.DesyncReports);
    }

    [Fact]
    public void AContinuedGameIsPlacedAgainAtOnceWhereTheGameOffersTheTiles()
    {
        var first = GroupTable("Anna");
        var group = GroupTests.Sample(moves: 0);
        first.Host.StartGame(500, GameSettings.Classic, StartOf(group), null);
        first.Pump(rounds: 30);
        for (var turn = 0; turn < 6; turn++)
        {
            first.PlayTurn();
        }

        var saved = first.Host.Placements.ToList();
        var second = GroupTable("Ben", "Dora");

        // Ben's game offers each tile a little later, so he falls behind the host.
        second.ClientGames[0].Delay = 3;
        second.Host.StartGame(500, GameSettings.Classic, StartOf(group, saved.Count), saved);
        var rounds = 0;
        while (second.Host.RestoredMoves == 0 && rounds++ < 40)
        {
            second.Pump(rounds: 1);
        }

        // All six in the same round: the game (here: without delay) decides how many fit.
        Assert.Equal(6, second.Host.RestoredMoves);
        Assert.False(second.Host.IsRestoring);

        // Ben sees that he is behind (his game then hurries); Dora's game kept up.
        Assert.True(second.Clients[0].QueuedPlacements > 1);
        Assert.Equal(0, second.Clients[1].QueuedPlacements);
        second.Pump(rounds: 40);
        Assert.Equal(0, second.Clients[0].QueuedPlacements);
        Assert.All(second.Clients, c => Assert.Equal(6, c.PlacementsApplied));
        Assert.Equal(0, second.Host.DesyncReports);
    }

    [Fact]
    public void RestoringStopsWhereTheSavedGameNoLongerFitsAndTheGameGoesOn()
    {
        var first = GroupTable("Anna");
        first.Host.StartGame(500, GameSettings.Classic, StartOf(GroupTests.Sample(moves: 0)), null);
        first.Pump(rounds: 30);
        for (var turn = 0; turn < 6; turn++)
        {
            first.PlayTurn();
        }

        // The fourth saved placement claims a cell that is not free in this game.
        var saved = first.Host.Placements.ToList();
        var bad = saved[3];
        saved[3] = new PlacementRecord(bad.Index, 0, 0, bad.Rotation, bad.TileSeed, bad.IsQuestTile, bad.PlacedByPlayer, bad.Score, bad.StackHeight, bad.GeneratedTiles, bad.QuestState);

        var second = GroupTable("Anna");
        second.Host.StartGame(500, GameSettings.Classic, StartOf(GroupTests.Sample(moves: 0), saved.Count), saved);
        second.Pump(rounds: 80);

        Assert.Equal(3, second.Host.RestoredMoves);
        Assert.Equal(3, second.Host.RestoreSkipped);
        Assert.Equal(3, second.Host.PlacementsConfirmed);
        Assert.True(second.Host.IsLocalTurn);
        second.PlayTurn();
        Assert.Equal(4, second.Clients[0].PlacementsApplied);
    }

    [Fact]
    public void GroupDataOutOfOrderGetsTheGuestDisconnected()
    {
        var table = GroupTable("Anna");
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new DocumentPartMessage(DocumentKind.GroupCopy, 1, 3, new byte[] { 1 })));
        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.Equal(1, table.Host.PlayerCount);
    }

    [Fact]
    public void GuestsMaySendOnlyCopiesAndHostsNever()
    {
        var table = GroupTable("Anna", "Ben");
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(DocumentAssembler.Split(DocumentKind.GroupStart, new byte[] { 1, 2 })[0]));
        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupCopy, GroupCodec.EncodeFile(GroupTests.Sample())))
        {
            table.Network.Host.Send(2, MessageCodec.Encode(part));
        }

        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.Equal(ClientState.Disconnected, table.Clients[1].State);
    }

    [Fact]
    public void AMalformedCopyGetsTheGuestDisconnectedAndALateOneIsIgnored()
    {
        var table = GroupTable("Anna", "Ben");
        table.Host.OfferGroup(GroupPlan.NewGame, GroupTests.Sample());
        table.Pump();

        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new GroupReplyMessage(0, copyFollows: true)));
        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupCopy, new byte[] { 9, 9, 9 }))
        {
            table.ClientEnds[0].SendRaw(MessageCodec.Encode(part));
        }

        // A copy for an offer that has been replaced since.
        table.Host.OfferGroup(GroupPlan.NewGame, GroupTests.Sample());
        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupCopy, GroupCodec.EncodeCopy(0, GroupTests.Sample(moves: 9))))
        {
            table.ClientEnds[1].SendRaw(MessageCodec.Encode(part));
        }

        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.NotEqual(ClientState.Disconnected, table.Clients[1].State);
        Assert.False(table.Host.TryTakeCopy(out _));
    }
}
