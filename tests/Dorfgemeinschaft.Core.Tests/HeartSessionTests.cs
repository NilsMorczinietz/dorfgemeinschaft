using System.Linq;
using Dorfgemeinschaft.Core.Tests.Support;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Hearts in the session: the shared stock, placing them, catching up, continuing and the end.</summary>
public partial class SessionTests
{
    private static Table HeartGame(HeartStock stock, params string[] guests)
    {
        var table = GroupTable(guests);
        table.Host.StartGame(500, GameSettings.Classic, null, null, null, stock);
        table.Pump();
        return table;
    }

    /// <summary>Whoever is on turn asks to place a tile with this heart; false if the host refuses the heart.</summary>
    private static bool PlaceWithHeart(Table table, HeartKind heart)
    {
        var (q, r) = table.HostGame.AnyValidCell();
        var before = table.Host.PlacementsConfirmed;
        if (table.Host.CurrentPlayer == HostSession.LocalPlayer)
        {
            Assert.True(table.Host.RequestLocalPlace(q, r, 2, heart));
            table.Pump();
            return table.Host.PlacementsConfirmed > before;
        }

        var client = table.Clients.Last(c => c.PlayerIndex == table.Host.CurrentPlayer);
        Assert.True(client.RequestLocalPlace(q, r, 2, heart));
        table.Pump();
        var placed = table.Host.PlacementsConfirmed > before;
        Assert.Equal(placed ? null : PlaceRejectReason.HeartNotAllowed, client.LastPlaceRejection);
        return placed;
    }

    private static void AssertSameHearts(Table table, params ClientSession[] clients)
    {
        foreach (var client in clients)
        {
            Assert.Equal(ClientState.Playing, client.State);
            Assert.Equal(table.Host.Hearts.Stock, client.Hearts.Stock);
            Assert.Equal(table.Host.Hearts.Left, client.Hearts.Left);
            Assert.Equal(table.Host.Hearts.Placed.Select(h => (h.Q, h.R, h.Kind)), client.Hearts.Placed.Select(h => (h.Q, h.R, h.Kind)));
            Assert.Equal(table.Host.Placements, client.Placements);
            Assert.Equal(table.Host.HeartPoints, client.HeartPoints);
        }
    }

    [Fact]
    public void EveryoneSharesTheStockAndTheHeartsLieForAll()
    {
        var table = HeartGame(new HeartStock(1, 1), "Anna", "Ben");
        AssertSameHearts(table, table.Clients.ToArray());
        Assert.Equal(new HeartStock(1, 1), table.Clients[0].Hearts.Left);

        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        AssertSameHearts(table, table.Clients.ToArray());
        Assert.Equal(new HeartStock(0, 1), table.Clients[1].Hearts.Left);
        Assert.Equal(20, table.Host.HeartPoints);

        // The next tile lies beside it: worth more now, without anything sent for it.
        Assert.True(PlaceWithHeart(table, HeartKind.Gold));
        AssertSameHearts(table, table.Clients.ToArray());
        Assert.Equal(40 + 40, table.Clients[0].HeartPoints);
        Assert.Equal(HeartStock.None, table.Host.Hearts.Left);
    }

    [Fact]
    public void AHeartThatIsNotThereOrNotAllowedHereIsRefusedAndThePlayerStaysOnTurn()
    {
        var table = HeartGame(new HeartStock(2, 0), "Anna");
        Assert.False(PlaceWithHeart(table, HeartKind.Gold));
        Assert.Equal(0, table.Host.CurrentPlayer);
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        Assert.False(PlaceWithHeart(table, HeartKind.Gold));
        Assert.Equal(1, table.Host.CurrentPlayer);
        Assert.True(PlaceWithHeart(table, HeartKind.None));

        // The third tile stands for a quest tile: no heart on it, but it can be placed without.
        Assert.False(PlaceWithHeart(table, HeartKind.Red));
        Assert.True(PlaceWithHeart(table, HeartKind.None));
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        Assert.False(PlaceWithHeart(table, HeartKind.Red));
        AssertSameHearts(table, table.Clients.ToArray());
        Assert.Equal(2, table.Host.Hearts.Placed.Count);
    }

    [Fact]
    public void AGameWithoutHeartsTakesNone()
    {
        var table = HeartGame(HeartStock.None, "Anna");
        Assert.False(PlaceWithHeart(table, HeartKind.Red));
        Assert.True(PlaceWithHeart(table, HeartKind.None));
        table.Host.EndGame(10);
        table.Pump();
        Assert.Equal(0, table.Clients[0].HeartPoints);
    }

    [Fact]
    public void TheHeldHeartIsShownToTheOthersButOnlyIfThereIsOne()
    {
        var table = HeartGame(new HeartStock(1, 0), "Anna", "Ben");
        Assert.True(table.Host.ShowLocalPreview(true, 1, 0, 3, HeartKind.Red));
        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal(HeartKind.Red, c.RemotePreview!.Value.Heart));

        table.PlayTurn();
        Assert.True(table.Clients[0].ShowLocalPreview(true, 2, 0, 3, HeartKind.Red));
        table.Pump();
        Assert.Equal(HeartKind.Red, table.Host.RemotePreview!.Value.Heart);
        Assert.Equal(HeartKind.Red, table.Clients[1].RemotePreview!.Value.Heart);

        // A modified guest shows one nobody has: the tile is shown without it.
        Assert.True(table.Clients[0].ShowLocalPreview(true, 2, 0, 3, HeartKind.Gold));
        table.Pump();
        Assert.True(table.Clients[1].RemotePreview!.Value.Visible);
        Assert.Equal(HeartKind.None, table.Host.RemotePreview!.Value.Heart);
        Assert.Equal(HeartKind.None, table.Clients[1].RemotePreview!.Value.Heart);
    }

    [Fact]
    public void WhoeverComesLaterOrComesBackHasTheSameHearts()
    {
        var table = HeartGame(new HeartStock(3, 1), "Anna");
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        Assert.True(PlaceWithHeart(table, HeartKind.Gold));

        var dora = table.Join(delay: 2, identity: new SessionIdentity("0.1.0", "1.2.3.3", "Dora"));
        table.Pump(rounds: 60);
        AssertSameHearts(table, table.Clients[0], dora);

        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        var anna = table.Join(identity: new SessionIdentity("0.1.0", "1.2.3.3", "Anna"));
        table.Pump(rounds: 60);
        Assert.Equal(1, anna.PlayerIndex);
        AssertSameHearts(table, dora, anna);
        Assert.Equal(new HeartStock(2, 0), anna.Hearts.Left);
    }

    [Fact]
    public void AGuestWhoseGameDriftedBuildsItAgainWithItsHearts()
    {
        var table = HeartGame(new HeartStock(2, 0), "Anna");
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        table.ClientGames[0].DriftOnce = true;
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        table.Pump(rounds: 60);
        Assert.Equal(2, table.ClientGames[0].GamesStarted);
        AssertSameHearts(table, table.Clients[0]);
        Assert.Equal(HeartStock.None, table.Clients[0].Hearts.Left);
    }

    [Fact]
    public void AContinuedGameHasItsHeartsBack()
    {
        var first = HeartGame(new HeartStock(2, 1), "Anna");
        Assert.True(PlaceWithHeart(first, HeartKind.Red));
        Assert.True(PlaceWithHeart(first, HeartKind.None));
        Assert.True(PlaceWithHeart(first, HeartKind.None));
        Assert.True(PlaceWithHeart(first, HeartKind.Gold));

        var second = GroupTable("Anna");
        second.Host.StartGame(500, GameSettings.Classic, null, first.Host.Placements, first.Host.Placers, first.Host.Hearts.Stock);
        second.Pump(rounds: 60);
        Assert.Equal(first.Host.Placements, second.Host.Placements);
        Assert.Equal(new HeartStock(1, 0), second.Host.Hearts.Left);
        AssertSameHearts(second, second.Clients[0]);
        Assert.Equal(first.Host.HeartPoints, second.Host.HeartPoints);
        Assert.True(PlaceWithHeart(second, HeartKind.Red));
        AssertSameHearts(second, second.Clients[0]);
    }

    [Fact]
    public void AtTheEndEveryoneHasTheHostsPoints()
    {
        var table = HeartGame(new HeartStock(2, 0), "Anna");
        Assert.True(PlaceWithHeart(table, HeartKind.Red));
        table.PlayTurn();
        var points = table.Host.HeartPoints;
        Assert.Equal(40, points);

        table.Host.EndGame(20, 1_766_000_000_000);
        table.Pump();
        Assert.Equal(points, table.Host.HeartPoints);
        Assert.Equal(points, table.Clients[0].HeartPoints);
    }

    [Fact]
    public void AHostWithMoreHeartsThanItSaidIsLeft()
    {
        // A modified host: one heart in the stock, two placed.
        var network = new LoopbackNetwork();
        var end = network.Connect();
        var client = new ClientSession(end, new FakeGame(), Identity);
        void Send(NetMessage message) => network.Host.Send(1, MessageCodec.Encode(message));
        client.Update();
        Send(new WelcomeMessage(1));
        Send(new StartGameMessage(500, 2, GameSettings.Classic, catchUp: false, new HeartStock(1, 0)));
        client.Update();
        client.Update();
        Send(new BeginMessage(0));

        var model = new FakeGame();
        model.StartNewGame(500, GameSettings.Classic, null);
        foreach (var player in new[] { 0, 1 })
        {
            var (q, r) = model.AnyValidCell();
            Assert.True(model.TryPlace(q, r, 0, out var placement));
            Send(new PlaceConfirmedMessage(player, 1 - player, placement.WithHeart(HeartKind.Red)));
            for (var i = 0; i < 5; i++)
            {
                client.Update();
            }

            Assert.Equal(player == 0 ? ClientState.Playing : ClientState.Disconnected, client.State);
        }

        Assert.Single(client.Hearts.Placed);
    }
}
