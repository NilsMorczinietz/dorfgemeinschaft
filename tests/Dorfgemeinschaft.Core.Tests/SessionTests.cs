using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Core.Tests.Support;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Protocol;
using Dorfgemeinschaft.Session;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public partial class SessionTests
{
    private static readonly SessionIdentity Identity = new("0.1.0", "1.2.3.3", "Player");

    /// <summary>A host and its clients on an in-memory network, each with its own game model.</summary>
    private sealed class Table
    {
        public Table(int clientCount, int hostDelay = 0, int clientDelay = 0, int maxPlayers = 4)
        {
            HostGame = new FakeGame { Delay = hostDelay };
            Host = new HostSession(Network.Host, HostGame, Identity, Log.Add, maxPlayers, () => Now);
            for (var i = 0; i < clientCount; i++)
            {
                Join(clientDelay);
            }

            Pump();
        }

        public LoopbackNetwork Network { get; } = new();

        /// <summary>The sessions' clock in milliseconds; only moves when a test moves it.</summary>
        public long Now { get; set; } = 1_000;

        public FakeGame HostGame { get; }

        public HostSession Host { get; }

        public List<ClientSession> Clients { get; } = new();

        public List<FakeGame> ClientGames { get; } = new();

        public List<LoopbackNetwork.End> ClientEnds { get; } = new();

        public List<string> Log { get; } = new();

        public ClientSession Join(int delay = 0, SessionIdentity? identity = null)
        {
            var end = Network.Connect();
            var game = new FakeGame { Delay = delay };
            var client = new ClientSession(end, game, identity ?? Identity, Log.Add, () => Now);
            ClientEnds.Add(end);
            ClientGames.Add(game);
            Clients.Add(client);
            return client;
        }

        public void Pump(int rounds = 12)
        {
            for (var i = 0; i < rounds; i++)
            {
                Host.Update();
                foreach (var client in Clients)
                {
                    client.Update();
                }
            }
        }

        public void Start(int seed = 500)
        {
            Host.StartGame(seed);
            Pump();
        }

        /// <summary>Lets whoever is on turn place one tile; returns that player's seat.</summary>
        public int PlayTurn()
        {
            var (q, r) = HostGame.AnyValidCell();
            var seat = Host.CurrentPlayer;
            var accepted = false;

            // Like a real player, wait until the own game shows the next tile.
            for (var attempt = 0; attempt < 20 && !accepted; attempt++)
            {
                accepted = seat == HostSession.LocalPlayer
                    ? Host.RequestLocalPlace(q, r, 2)
                    : Clients.Where((c, i) => ClientEnds[i].IsConnected).Single(c => c.PlayerIndex == seat).RequestLocalPlace(q, r, 2);
            }

            Assert.True(accepted, $"player {seat} could not request a placement");
            Pump();
            return seat;
        }
    }

    [Fact]
    public void ClientsJoinAndGetSeatsInOrder()
    {
        var table = new Table(clientCount: 3);

        Assert.Equal(4, table.Host.PlayerCount);
        Assert.Equal(new[] { 1, 2, 3 }, table.Clients.Select(c => c.PlayerIndex));
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Lobby, c.State));
    }

    [Theory]
    [InlineData("9.9.9", "1.2.3.3", RejectReason.ModVersionMismatch, "0.1.0")]
    [InlineData("0.1.0", "1.0.0.0", RejectReason.GameVersionMismatch, "1.2.3.3")]
    public void DifferentVersionsAreRejectedWithTheExpectedVersion(string mod, string game, RejectReason reason, string expected)
    {
        var table = new Table(clientCount: 0);
        var client = table.Join(identity: new SessionIdentity(mod, game, "Other"));
        table.Pump();

        Assert.Equal(ClientState.Rejected, client.State);
        Assert.Equal(reason, client.Rejection!.Reason);
        Assert.Equal(expected, client.Rejection.Expected);
        Assert.Equal(1, table.Host.PlayerCount);
    }

    [Fact]
    public void DifferentProtocolIsRejected()
    {
        var table = new Table(clientCount: 0);
        var end = table.Network.Connect();
        end.SendRaw(MessageCodec.Encode(new HelloMessage(ProtocolVersion.Current + 1, "0.1.0", "1.2.3.3", "Old")));
        table.Pump();

        Assert.Contains(end.Events, e => e.Kind == TransportEventKind.Packet
            && MessageCodec.TryDecode(e.Packet, out var m) && m is RejectMessage { Reason: RejectReason.ProtocolMismatch });
        Assert.Equal(1, table.Host.PlayerCount);
    }

    [Fact]
    public void FullAndRunningGamesRefuseNewPlayers()
    {
        var table = new Table(clientCount: 1, maxPlayers: 2);
        var third = table.Join();
        table.Pump();
        Assert.Equal(RejectReason.GameFull, third.Rejection!.Reason);

        table.Start();
        var late = table.Join();
        table.Pump();
        Assert.Equal(RejectReason.GameAlreadyRunning, late.Rejection!.Reason);
    }

    [Fact]
    public void OnlyAdmittedPlayersSitDownAndTheyMayComeBack()
    {
        var table = new Table(clientCount: 0);
        var admitted = new System.Collections.Generic.HashSet<string> { SessionIdentity.KeyForName("Anna") };
        table.Host.Admits = key => admitted.Contains(key) ? Admission.Admitted : Admission.NotInvited;

        var anna = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        var stranger = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump();
        Assert.Equal(1, anna.PlayerIndex);
        Assert.Equal(RejectReason.NotInvited, stranger.Rejection!.Reason);
        Assert.Equal(2, table.Host.PlayerCount);

        // Invited while the table is open: let in from then on.
        admitted.Add(SessionIdentity.KeyForName("Dora"));
        var dora = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump();
        Assert.Equal(2, dora.PlayerIndex);

        // Whoever had a seat comes back to the running game, even if no longer on the list.
        table.Start();
        admitted.Clear();
        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        var back = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Pump(rounds: 30);
        Assert.Null(back.Rejection);
        Assert.Equal(1, back.PlayerIndex);
    }

    [Fact]
    public void ARemovedPlayerIsSentAwayAndCannotComeBackNotEvenToTheirSeat()
    {
        var table = new Table(clientCount: 0);
        var removed = new System.Collections.Generic.HashSet<string>();
        table.Host.Admits = key => removed.Contains(key) ? Admission.Removed : Admission.Admitted;
        var anna = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        var ben = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Ben"));
        table.Pump();

        // In the lobby: Ben goes, told why; the seats close up.
        Assert.Equal(2, table.Host.SeatOf(SessionIdentity.KeyForName("Ben")));
        removed.Add(SessionIdentity.KeyForName("Ben"));
        Assert.True(table.Host.SendAway(2));
        table.Pump();
        Assert.Equal(RejectReason.Removed, ben.Rejection!.Reason);
        Assert.Equal(2, table.Host.PlayerCount);
        Assert.False(table.Host.SendAway(0));
        Assert.Null(table.Host.SeatOf(SessionIdentity.KeyForName("Ben")));

        var benAgain = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Ben"));
        table.Pump();
        Assert.Equal(RejectReason.Removed, benAgain.Rejection!.Reason);

        // In the running game: Anna goes, her seat stays free, and she may not take it again.
        table.Start();
        removed.Add(SessionIdentity.KeyForName("Anna"));
        Assert.True(table.Host.SendAway(1));
        table.Pump();
        Assert.Equal(RejectReason.Removed, anna.Rejection!.Reason);
        Assert.Contains(table.Host.Seats, s => s.Index == 1 && s.Status == SeatStatus.Left);
        var annaAgain = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Pump(rounds: 30);
        Assert.Equal(RejectReason.Removed, annaAgain.Rejection!.Reason);
        Assert.Equal(1, table.Host.PlayerCount);
    }

    [Fact]
    public void GameBeginsOnlyWhenEveryoneIsReady()
    {
        var table = new Table(clientCount: 2, hostDelay: 3, clientDelay: 30);

        table.Host.StartGame(500);
        table.Pump(rounds: 10);
        Assert.Equal(HostState.Starting, table.Host.State);
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Starting, c.State));

        table.Pump(rounds: 40);
        Assert.Equal(HostState.Playing, table.Host.State);
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Playing, c.State));
        Assert.True(table.Host.IsLocalTurn);
        Assert.All(table.Clients, c => Assert.False(c.IsLocalTurn));
    }

    [Fact]
    public void ClientWithDifferentGameSetupIsDroppedBeforeTheGameBegins()
    {
        var table = new Table(clientCount: 2);
        table.ClientGames[0].SeedOffset = 1;

        table.Start();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.Equal(2, table.Host.PlayerCount);
        Assert.Equal(HostState.Playing, table.Host.State);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void PlayersTakeTurnsAndAllGamesStayIdentical(int clientCount)
    {
        var table = new Table(clientCount, hostDelay: 2, clientDelay: 3);
        table.Start();

        var seats = new List<int>();
        for (var turn = 0; turn < 12; turn++)
        {
            seats.Add(table.PlayTurn());
        }

        Assert.Equal(Enumerable.Range(0, 12).Select(i => i % (clientCount + 1)), seats);
        Assert.Equal(12, table.Host.PlacementsConfirmed);
        Assert.All(table.Clients, c => Assert.Equal(12, c.PlacementsApplied));
        Assert.All(table.ClientGames, g => Assert.Equal(table.HostGame.Placed, g.Placed));
        Assert.Equal(0, table.Host.DesyncReports);
    }

    [Fact]
    public void RequestOutOfTurnIsRejectedAndChangesNothing()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        // Player 2 forges a request although the host is on turn.
        table.ClientEnds[1].SendRaw(MessageCodec.Encode(new PlaceRequestMessage(1, 0, 0, 500)));
        table.Pump();

        Assert.Equal(0, table.Host.PlacementsConfirmed);
        Assert.Equal(0, table.HostGame.Placed);
        Assert.True(table.Host.IsLocalTurn);
        Assert.False(table.Clients[1].RequestLocalPlace(1, 0, 0));
    }

    [Fact]
    public void InvalidPlacementIsRejectedAndTheTurnStays()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        table.PlayTurn();
        var client = table.Clients[0];

        Assert.True(client.RequestLocalPlace(50, 50, 0));        // not next to any tile
        table.Pump();
        Assert.Equal(PlaceRejectReason.InvalidPlacement, client.LastPlaceRejection);
        Assert.True(client.IsLocalTurn);

        table.PlayTurn();
        Assert.Equal(2, table.Host.PlacementsConfirmed);
    }

    [Fact]
    public void RequestForAnOutdatedTileIsRejected()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        table.PlayTurn();

        // A request that names a tile other than the one the host is about to place.
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new PlaceRequestMessage(2, 0, 0, tileSeed: 1)));
        table.Host.Update();
        table.Host.Update();

        Assert.Equal(1, table.Host.PlacementsConfirmed);
        Assert.Equal(1, table.Host.CurrentPlayer);
        Assert.Contains(table.ClientEnds[0].Events, e => MessageCodec.TryDecode(e.Packet, out var m)
            && m is PlaceRejectedMessage { Reason: PlaceRejectReason.StaleTile });
    }

    [Fact]
    public void ClientThatKeepsDriftingIsRemovedAfterTryingToCatchUp()
    {
        var table = new Table(clientCount: 2);
        table.ClientGames[1].ScoreOffset = 5;
        table.Start();

        table.PlayTurn();
        table.Pump(rounds: 40);

        var drifting = table.Clients[1];
        Assert.Equal(ClientState.Rejected, drifting.State);
        Assert.Equal(RejectReason.GameKeepsDiverging, drifting.Rejection!.Reason);
        Assert.Equal(HostSession.MaxResyncsPerPlayer + 1, table.Host.DesyncReports);
        Assert.Equal(HostSession.MaxResyncsPerPlayer + 1, table.ClientGames[1].GamesStarted);
        Assert.Equal(ClientState.Playing, table.Clients[0].State);
        Assert.Equal(1, table.PlayTurn());
        Assert.Equal(0, table.PlayTurn());
        Assert.Equal(1, table.PlayTurn());
    }

    [Fact]
    public void DriftingClientRebuildsTheGameAndPlaysOn()
    {
        var table = new Table(clientCount: 2, clientDelay: 2);
        table.Start();
        for (var turn = 0; turn < 4; turn++)
        {
            table.PlayTurn();
        }

        table.ClientGames[0].DriftOnce = true;
        table.PlayTurn();
        table.Pump(rounds: 60);

        var client = table.Clients[0];
        Assert.Equal(ClientState.Playing, client.State);
        Assert.Equal(1, client.Resyncs);
        Assert.Equal(2, table.ClientGames[0].GamesStarted);
        Assert.Equal(1, table.Host.DesyncReports);
        Assert.Equal(1, table.Host.CatchUps);
        Assert.Equal(5, client.PlacementsApplied);
        Assert.All(table.Host.Seats, s => Assert.Equal(SeatStatus.Playing, s.Status));

        var seats = new List<int>();
        for (var turn = 0; turn < 6; turn++)
        {
            seats.Add(table.PlayTurn());
        }

        Assert.Contains(1, seats);
        Assert.All(table.ClientGames, g => Assert.Equal(table.HostGame.Placed, g.Placed));
        Assert.Equal(1, table.Host.DesyncReports);
    }

    [Fact]
    public void PlayerLeavingWhileAPlacementIsStillQueuedKeepsTheTurnOrderRight()
    {
        // Seat 3 has a slow game: confirmations queue up there while things move on.
        var table = new Table(clientCount: 2);
        var slow = table.Join(delay: 8);
        table.Pump();
        table.Start();
        table.PlayTurn();                       // host; seat 1 is next

        var (q, r) = table.HostGame.AnyValidCell();
        Assert.True(table.Clients[0].RequestLocalPlace(q, r, 0));
        table.Host.Update();                    // confirmed, seat 2 is next
        table.ClientEnds[1].Disconnect(0);
        table.Host.Update();                    // seat 2 left, seat 3 is next
        slow.Update();

        Assert.Equal(3, table.Host.CurrentPlayer);
        table.Pump(rounds: 30);
        Assert.Equal(3, slow.CurrentPlayer);
        Assert.True(slow.IsLocalTurn);
        Assert.Equal(3, table.PlayTurn());
        Assert.Equal(0, table.PlayTurn());
    }

    [Fact]
    public void PlayerWhoLeftComesBackCatchesUpAndTakesTurnsAgain()
    {
        var table = new Table(clientCount: 0);
        table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Ben"));
        table.Pump();
        table.Start();
        for (var turn = 0; turn < 5; turn++)
        {
            table.PlayTurn();
        }

        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        Assert.Equal(SeatStatus.Left, table.Host.Seats[1].Status);
        table.PlayTurn();
        table.PlayTurn();

        var back = table.Join(delay: 3, identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Pump(rounds: 2);
        Assert.Equal(1, back.PlayerIndex);
        Assert.True(back.IsCatchingUp);
        Assert.Equal(SeatStatus.CatchingUp, table.Host.Seats[1].Status);
        Assert.Equal(SeatStatus.CatchingUp, table.Clients[1].Seats[1].Status);

        // Nobody waits for a player who is still catching up.
        Assert.NotEqual(1, table.PlayTurn());
        table.Pump(rounds: 80);

        Assert.Equal(ClientState.Playing, back.State);
        Assert.False(back.IsCatchingUp);
        Assert.Equal(table.HostGame.Placed, table.ClientGames[2].Placed);
        Assert.Equal(table.Host.PlacementsConfirmed, back.PlacementsApplied);
        Assert.Equal(new[] { "Player", "Anna", "Ben" }, back.Seats.Select(s => s.Name));
        Assert.All(new[] { table.Host.Seats, back.Seats, table.Clients[1].Seats }, seats =>
            Assert.All(seats, s => Assert.Equal(SeatStatus.Playing, s.Status)));

        var seatsPlayed = new List<int>();
        for (var turn = 0; turn < 6; turn++)
        {
            seatsPlayed.Add(table.PlayTurn());
        }

        Assert.Contains(1, seatsPlayed);
        Assert.All(table.ClientGames.Skip(1), g => Assert.Equal(table.HostGame.Placed, g.Placed));
        Assert.Equal(0, table.Host.DesyncReports);
    }

    [Fact]
    public void AGameBegunAloneTakesFriendsOnNewSeatsUntilTheTableIsFull()
    {
        var table = new Table(clientCount: 0, maxPlayers: 3);
        table.Start();
        for (var turn = 0; turn < 4; turn++)
        {
            Assert.Equal(HostSession.LocalPlayer, table.PlayTurn());
        }

        // Anna comes while the host plays alone: a new seat, she catches up.
        var anna = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Pump(rounds: 80);
        Assert.Null(anna.Rejection);
        Assert.Equal(1, anna.PlayerIndex);
        Assert.Equal(ClientState.Playing, anna.State);
        Assert.Equal(table.HostGame.Placed, table.ClientGames[0].Placed);
        table.PlayTurn();
        table.PlayTurn();

        // Ben too; Anna learns of the new seat.
        var ben = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Ben"));
        table.Pump(rounds: 80);
        Assert.Equal(2, ben.PlayerIndex);
        Assert.Equal(new[] { "Player", "Anna", "Ben" }, anna.Seats.Select(s => s.Name));
        Assert.All(new[] { table.Host.Seats, anna.Seats, ben.Seats }, seats =>
            Assert.All(seats, s => Assert.Equal(SeatStatus.Playing, s.Status)));

        // Everyone takes turns; the boards stay the same.
        var seatsPlayed = new List<int>();
        for (var turn = 0; turn < 6; turn++)
        {
            seatsPlayed.Add(table.PlayTurn());
        }

        Assert.Equal(new[] { 0, 1, 2 }, seatsPlayed.Distinct().OrderBy(i => i));
        Assert.All(table.ClientGames, g => Assert.Equal(table.HostGame.Placed, g.Placed));
        Assert.Equal(0, table.Host.DesyncReports);

        // The table is full now.
        var dora = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump();
        Assert.Equal(RejectReason.GameAlreadyRunning, dora.Rejection!.Reason);
        Assert.Equal(3, table.Host.Seats.Count);
    }

    [Fact]
    public void CatchingUpASecondTimeLastsUntilTheWholeRecordIsApplied()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        table.PlayTurn();
        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        var back = table.Join(delay: 2);
        table.Pump(rounds: 60);
        Assert.False(back.IsCatchingUp);
        for (var turn = 0; turn < 4; turn++)
        {
            table.PlayTurn();
        }

        // The record now holds this seat's earlier "back in the game"; replaying it must not end the catching up.
        table.ClientGames[2].DriftOnce = true;
        table.PlayTurn();
        var caughtUpAt = -1;
        for (var round = 0; round < 200 && caughtUpAt < 0; round++)
        {
            table.Pump(rounds: 1);
            if (back.State == ClientState.Playing && !back.IsCatchingUp)
            {
                caughtUpAt = back.PlacementsApplied;
            }
        }

        Assert.Equal(2, table.ClientGames[2].GamesStarted);
        Assert.Equal(table.Host.PlacementsConfirmed, caughtUpAt);
    }

    [Fact]
    public void ReturningPlayerGetsTheirOwnSeatBackWhenSeveralAreFree()
    {
        var table = new Table(clientCount: 0);
        foreach (var name in new[] { "Anna", "Ben", "Cleo" })
        {
            table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", name));
        }

        table.Pump();
        table.Start();
        table.ClientEnds[0].Disconnect(0);
        table.ClientEnds[1].Disconnect(0);
        table.Pump();

        var ben = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Ben"));
        var stranger = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        var oneTooMany = table.Join();
        table.Pump(rounds: 30);

        Assert.Equal(2, ben.PlayerIndex);
        Assert.Equal(1, stranger.PlayerIndex);
        Assert.Equal(RejectReason.GameAlreadyRunning, oneTooMany.Rejection!.Reason);
        Assert.Equal(new[] { "Player", "Dora", "Ben", "Cleo" }, table.Host.Seats.Select(s => s.Name));
    }

    [Fact]
    public void GameOverWhileCatchingUpEndsThatPlayersGameToo()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        table.PlayTurn();
        table.PlayTurn();
        var client = table.Clients[0];
        var clientGame = table.ClientGames[0];

        // The host's next placement comes out different on the client, whose new game then takes long to set up.
        clientGame.DriftOnce = true;
        clientGame.Delay = 1_000;
        Assert.True(table.Host.RequestLocalPlace(table.HostGame.AnyValidCell().Q, 0, 0));
        table.Host.Update();
        client.Update();
        Assert.Equal(ClientState.Resyncing, client.State);
        table.Host.Update();
        client.Update();
        Assert.Equal(ClientState.Starting, client.State);
        Assert.True(client.IsCatchingUp);

        table.Host.EndGame(score: 20);
        table.Pump();

        Assert.Equal(ClientState.Over, table.Clients[0].State);
    }

    [Fact]
    public void SilentPlayerIsRemovedAndTheGameGoesOn()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        // Client 1 freezes; host and client 2 keep running and talking.
        for (var second = 0; second < 40; second++)
        {
            table.Now += 1_000;
            table.Host.Update();
            table.Clients[1].Update();
        }

        Assert.Equal(SeatStatus.Left, table.Host.Seats[1].Status);
        Assert.Equal(SeatStatus.Playing, table.Host.Seats[2].Status);
        Assert.Equal(ClientState.Playing, table.Clients[1].State);
        Assert.Contains(table.Log, line => line.Contains("not been heard from", System.StringComparison.Ordinal));
    }

    [Fact]
    public void PlayersWhoKeepTalkingAreNeverTimedOut()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        for (var step = 0; step < 300; step++)
        {
            table.Now += 500;
            table.Pump(rounds: 1);
        }

        Assert.Equal(3, table.Host.PlayerCount);
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Playing, c.State));
    }

    [Fact]
    public void SilentHostIsNoticed()
    {
        var table = new Table(clientCount: 1);
        table.Start();

        table.Now += HostSession.SilenceTimeoutMs + 1;
        table.Clients[0].Update();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
    }

    [Fact]
    public void ConnectionThatNeverIntroducesItselfIsClosed()
    {
        var table = new Table(clientCount: 1);
        var mute = table.Network.Connect();
        table.Host.Update();

        // The real player keeps talking; the mute connection never says a word.
        for (var waited = 0L; waited <= HostSession.HelloTimeoutMs; waited += 1_000)
        {
            table.Now += 1_000;
            table.Pump(rounds: 1);
        }

        Assert.Contains(mute.Events, e => e.Kind == TransportEventKind.Disconnected);
        Assert.Equal(2, table.Host.PlayerCount);
    }

    [Fact]
    public void FloodingPlayerIsDisconnected()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        var ping = MessageCodec.Encode(PingMessage.Instance);
        for (var i = 0; i < MessageSamples.FloodSize; i++)
        {
            table.ClientEnds[0].SendRaw(ping);
        }

        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.Equal(2, table.Host.PlayerCount);
        Assert.Contains(table.Log, line => line.Contains("too many packets", System.StringComparison.Ordinal));
    }

    [Fact]
    public void BusyButHonestPlayerStaysWithinTheBudget()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        var ping = MessageCodec.Encode(PingMessage.Instance);

        // Ten packets a second for a minute: far more than a person causes.
        for (var i = 0; i < 600; i++)
        {
            table.Now += 100;
            table.ClientEnds[0].SendRaw(ping);
            table.Pump(rounds: 1);
        }

        Assert.Equal(2, table.Host.PlayerCount);
    }

    [Theory]
    [InlineData(new byte[] { 0xff, 1, 2 })]                 // not a message
    [InlineData(new byte[] { (byte)MessageType.Begin, 0, 0, 0, 0, 0 })] // a valid, but host-only message
    public void MalformedOrForbiddenPacketsGetThePeerDisconnected(byte[] packet)
    {
        var table = new Table(clientCount: 2);
        table.Start();

        table.ClientEnds[0].SendRaw(packet);
        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
        Assert.Equal(2, table.Host.PlayerCount);
        Assert.Equal(HostState.Playing, table.Host.State);
    }

    [Fact]
    public void LeavingPlayerIsSkipped()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        table.PlayTurn();                           // host; now player 1 is on turn

        table.ClientEnds[0].Disconnect(0);
        table.Pump();

        Assert.Equal(2, table.Host.CurrentPlayer);
        Assert.Equal(2, table.Clients[1].CurrentPlayer);
        Assert.Equal(2, table.PlayTurn());
        Assert.Equal(0, table.PlayTurn());
        Assert.Equal(2, table.PlayTurn());
    }

    [Fact]
    public void SeatsCloseUpWhenSomeoneLeavesTheLobby()
    {
        var table = new Table(clientCount: 3);

        table.ClientEnds[0].Disconnect(0);
        table.Pump();

        Assert.Equal(3, table.Host.PlayerCount);
        Assert.Equal(new[] { 1, 2 }, table.Clients.Skip(1).Select(c => c.PlayerIndex));
    }

    [Fact]
    public void GameOverReachesEveryone()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        table.PlayTurn();

        table.Host.EndGame(score: 10);
        table.Pump();

        Assert.Equal(HostState.Over, table.Host.State);
        Assert.All(table.Clients, c => Assert.Equal(ClientState.Over, c.State));
        Assert.False(table.Host.RequestLocalPlace(5, 0, 0));
    }

    [Fact]
    public void GameOverDoesNotOvertakeConfirmedPlacements()
    {
        var table = new Table(clientCount: 1, clientDelay: 8);
        table.Start();
        table.PlayTurn();
        table.PlayTurn();
        var client = table.Clients[0];

        // The host places its tile and ends the game at once; the client's game is still busy.
        Assert.True(table.Host.RequestLocalPlace(table.HostGame.AnyValidCell().Q, 0, 0));
        table.Host.Update();
        table.Host.EndGame(score: 30);
        client.Update();

        Assert.Equal(ClientState.Playing, client.State);
        Assert.Equal(2, client.PlacementsApplied);

        table.Pump();

        Assert.Equal(ClientState.Over, client.State);
        Assert.Equal(3, client.PlacementsApplied);
        Assert.Equal(table.HostGame.Placed, table.ClientGames[0].Placed);
    }

    [Fact]
    public void EveryoneLearnsWhoSitsWhereAndWhoLeft()
    {
        var table = new Table(clientCount: 0);
        table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", new string('x', 40)));
        table.Pump();
        Assert.Equal(3, table.Clients[0].Seats.Count);

        table.Start();

        var expected = new[] { "Player", "Anna", new string('x', PlayerName.MaxCharacters) };
        Assert.Equal(expected, table.Host.Seats.Select(s => s.Name));
        Assert.All(table.Clients, c => Assert.Equal(expected, c.Seats.Select(s => s.Name)));
        Assert.All(table.Clients, c => Assert.Equal(new[] { 0, 1, 2 }, c.Seats.Select(s => s.Index)));
        Assert.All(table.Host.Seats, s => Assert.True(s.Present));

        table.ClientEnds[0].Disconnect(0);
        table.Pump();

        Assert.Equal(new[] { true, false, true }, table.Host.Seats.Select(s => s.Present));
        Assert.Equal(new[] { true, false, true }, table.Clients[1].Seats.Select(s => s.Present));
    }

    [Fact]
    public void GuestsSeeTheTableAlreadyInTheLobby()
    {
        var table = new Table(clientCount: 0);
        foreach (var name in new[] { "Anna", "Ben", "Cleo" })
        {
            table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", name));
        }

        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal(new[] { "Player", "Anna", "Ben", "Cleo" }, c.Seats.Select(s => s.Name)));
        Assert.All(table.Clients, c => Assert.All(c.Seats, s => Assert.Equal(SeatStatus.Playing, s.Status)));

        table.ClientEnds[1].Disconnect(0);
        table.Pump();

        Assert.Equal(new[] { "Player", "Anna", "Cleo" }, table.Clients[0].Seats.Select(s => s.Name));
        Assert.Equal(new[] { "Player", "Anna", "Cleo" }, table.Clients[2].Seats.Select(s => s.Name));
        Assert.Equal(2, table.Clients[2].PlayerIndex);
    }

    [Fact]
    public void EveryoneElseSeesWhereThePlayerOnTurnHoldsTheTile()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        // The host's turn: only the host may show a preview.
        Assert.False(table.Clients[0].ShowLocalPreview(true, 1, 0, 3));
        Assert.True(table.Host.ShowLocalPreview(true, 2, -1, 4));
        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal((0, true, 2, -1, 4), Tuple(c.RemotePreview)));
        Assert.Null(table.Host.RemotePreview);

        table.PlayTurn();
        Assert.All(table.Clients, c => Assert.Null(c.RemotePreview));

        // Player 1's turn: the host and player 2 see it, player 1 itself does not.
        Assert.True(table.Clients[0].ShowLocalPreview(false, 0, 0, 0));
        Assert.True(table.Clients[0].ShowLocalPreview(true, 5, 6, 1));
        table.Pump();
        Assert.Equal((1, true, 5, 6, 1), Tuple(table.Host.RemotePreview));
        Assert.Equal((1, true, 5, 6, 1), Tuple(table.Clients[1].RemotePreview));
        Assert.Null(table.Clients[0].RemotePreview);

        table.PlayTurn();
        Assert.Null(table.Host.RemotePreview);
        Assert.Null(table.Clients[1].RemotePreview);
    }

    [Fact]
    public void PreviewFromAPlayerNotOnTurnIsIgnoredNotPunished()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        // Player 2 claims a preview during the host's turn (late, or forged).
        table.ClientEnds[1].SendRaw(MessageCodec.Encode(new PreviewMessage(0, true, 3, 3, 0)));
        table.Pump();

        Assert.Null(table.Host.RemotePreview);
        Assert.Null(table.Clients[0].RemotePreview);
        Assert.Equal(3, table.Host.PlayerCount);
        Assert.Equal(0, table.PlayTurn());
    }

    [Fact]
    public void PlayersNotOnTurnShowTheOthersWhereTheyPoint()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        // The host's turn: the host holds the tile and cannot point; the two clients can.
        Assert.False(table.Host.ShowLocalPointer(true, 1, 1));
        Assert.True(table.Clients[0].ShowLocalPointer(true, 2, -1));
        Assert.True(table.Clients[1].ShowLocalPointer(true, 3, 4));
        table.Pump();
        Assert.Equal(new[] { (1, 2, -1), (2, 3, 4) }, Pointers(table.Host.RemotePointers));
        Assert.Equal(new[] { (2, 3, 4) }, Pointers(table.Clients[0].RemotePointers));
        Assert.Equal(new[] { (1, 2, -1) }, Pointers(table.Clients[1].RemotePointers));

        // Pointing at nothing takes the mark away.
        Assert.True(table.Clients[1].ShowLocalPointer(false, 0, 0));
        table.Pump();
        Assert.Equal(new[] { (1, 2, -1) }, Pointers(table.Host.RemotePointers));
        Assert.Empty(table.Clients[0].RemotePointers);

        // Player 1's turn: its pointer gives way to its tile; now the host may point.
        table.PlayTurn();
        Assert.Empty(table.Host.RemotePointers);
        Assert.Empty(table.Clients[1].RemotePointers);
        Assert.False(table.Clients[0].ShowLocalPointer(true, 5, 5));
        Assert.True(table.Host.ShowLocalPointer(true, 0, 2));
        table.Pump();
        Assert.Equal(new[] { (0, 0, 2) }, Pointers(table.Clients[0].RemotePointers));
        Assert.Equal(new[] { (0, 0, 2) }, Pointers(table.Clients[1].RemotePointers));
    }

    [Fact]
    public void PointerFromThePlayerOnTurnIsIgnoredNotPunished()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        table.PlayTurn();

        // Player 1 is on turn and points anyway (a message that crossed the turn change, or forged).
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new PointerMessage(2, true, 3, 3)));
        table.Pump();

        Assert.Empty(table.Host.RemotePointers);
        Assert.Empty(table.Clients[1].RemotePointers);
        Assert.Equal(3, table.Host.PlayerCount);
        Assert.Equal(1, table.PlayTurn());
    }

    [Fact]
    public void APlayerWhoLeavesStopsPointing()
    {
        var table = new Table(clientCount: 2);
        table.Start();
        Assert.True(table.Clients[1].ShowLocalPointer(true, 3, 4));
        table.Pump();
        Assert.Single(table.Clients[0].RemotePointers);

        table.ClientEnds[1].Disconnect(0);
        table.Pump();

        Assert.Empty(table.Host.RemotePointers);
        Assert.Empty(table.Clients[0].RemotePointers);
    }

    [Fact]
    public void APingReachesEveryoneOncePerSecondAtMost()
    {
        var table = new Table(clientCount: 2);
        table.Start();

        Assert.True(table.Clients[0].SendLocalBeacon(4, -2));
        Assert.False(table.Clients[0].SendLocalBeacon(5, -2));
        table.Pump();
        Assert.Equal(new[] { (1, 4, -2) }, Beacons(table.Host.RecentBeacons));
        Assert.Equal(new[] { (1, 4, -2) }, Beacons(table.Clients[0].RecentBeacons));
        Assert.Equal(new[] { (1, 4, -2) }, Beacons(table.Clients[1].RecentBeacons));

        // A client that ignores its own limit gets no further: the host drops the extra pings, without punishment.
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new BeaconMessage(1, 6, 6)));
        table.Pump();
        Assert.Single(table.Clients[1].RecentBeacons);
        Assert.Equal(3, table.Host.PlayerCount);

        // A second later, and from the host itself, pings go through again; the sender's index is the host's to set.
        table.Now += BeaconLog.IntervalMs;
        table.ClientEnds[0].SendRaw(MessageCodec.Encode(new BeaconMessage(2, 6, 6)));
        Assert.True(table.Host.SendLocalBeacon(0, 0));
        table.Pump();
        Assert.Equal(new[] { (1, 4, -2), (0, 0, 0), (1, 6, 6) }, Beacons(table.Clients[1].RecentBeacons));
        Assert.Equal(new[] { (1, 4, -2), (0, 0, 0) }, Beacons(table.Clients[0].RecentBeacons));
    }

    [Fact]
    public void EveryoneKnowsWhoPlacedTheLatestTile()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        var (q, r) = table.HostGame.AnyValidCell();
        table.PlayTurn();

        Assert.Equal((0, q, r, 1), Mark(table.Host.LastPlacement));
        Assert.Equal((0, q, r, 1), Mark(table.Clients[0].LastPlacement));

        var next = table.HostGame.AnyValidCell();
        table.PlayTurn();
        Assert.Equal((1, next.Q, next.R, 2), Mark(table.Clients[0].LastPlacement));
    }

    private static (int, int, int)[] Beacons(IReadOnlyList<PlayerBeacon> beacons) =>
        beacons.Select(b => (b.PlayerIndex, b.Q, b.R)).ToArray();

    private static (int, int, int)[] Pointers(IReadOnlyList<PlayerPointer> pointers) =>
        pointers.Select(p => (p.PlayerIndex, p.Q, p.R)).ToArray();

    private static (int, bool, int, int, int)? Tuple(PlayerPreview? preview) =>
        preview is { } p ? (p.PlayerIndex, p.Visible, p.Q, p.R, p.Rotation) : null;

    private static (int, int, int, int)? Mark(PlacementMark? mark) =>
        mark is { } m ? (m.PlayerIndex, m.Q, m.R, m.Number) : null;

    [Fact]
    public void PlayerNamesAreOnlyAcceptedBeforeTheGame()
    {
        var table = new Table(clientCount: 1);
        table.Start();

        table.Network.Host.Send(1, MessageCodec.Encode(new PlayerInfoMessage(0, "Mallory", 2)));
        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
    }

    [Fact]
    public void PlayerWithOtherGameContentIsToldAndRemovedTheOthersPlay()
    {
        var table = new Table(clientCount: 2);
        table.ClientGames[1].ContentHash = 78;

        table.Start();

        var odd = table.Clients[1];
        Assert.Equal(ClientState.Rejected, odd.State);
        Assert.Equal(RejectReason.GameContentMismatch, odd.Rejection!.Reason);
        Assert.Equal(HostState.Playing, table.Host.State);
        Assert.Equal(ClientState.Playing, table.Clients[0].State);
        Assert.Equal(2, table.Host.PlayerCount);

        table.PlayTurn();
        table.PlayTurn();
        Assert.Equal(2, table.Clients[0].PlacementsApplied);
        Assert.Equal(new[] { true, true, false }, table.Host.Seats.Select(s => s.Present));
    }

    [Fact]
    public void DifferentQuestStateIsADesync()
    {
        var table = new Table(clientCount: 1);
        table.Start();
        table.PlayTurn();

        // Same tiles, same score, but the quests went another way.
        table.ClientGames[0].DriftOnce = true;
        table.PlayTurn();
        table.Pump(rounds: 30);

        Assert.Equal(1, table.Clients[0].Resyncs);
        Assert.Equal(1, table.Host.DesyncReports);
        Assert.Equal(ClientState.Playing, table.Clients[0].State);
    }

    [Fact]
    public void LostHostIsNoticed()
    {
        var table = new Table(clientCount: 1);
        table.Start();

        table.Network.Host.Disconnect(1);
        table.Pump();

        Assert.Equal(ClientState.Disconnected, table.Clients[0].State);
    }
}
