using System.Linq;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Settings in the session: shown in the lobby, sent with the start, the same for whoever catches up.</summary>
public partial class SessionTests
{
    private static readonly GameSettings Rules = GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.Water, 9).WithRule(CustomRule.Density, 2);

    [Fact]
    public void GuestsSeeTheLobbySettingsAndStartWithWhatTheStartSays()
    {
        var table = new Table(clientCount: 2);
        table.Host.ShowSettings(GameSettings.ForMode(SharedMode.Hard));
        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal(GameSettings.ForMode(SharedMode.Hard), c.LobbySettings));

        // Somebody joining later sees them too.
        var late = table.Join();
        table.Pump();
        Assert.Equal(GameSettings.ForMode(SharedMode.Hard), late.LobbySettings);

        table.Host.ShowSettings(Rules);
        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal(Rules, c.LobbySettings));

        table.Host.StartGame(321, Rules, null, null);
        table.Pump(rounds: 30);
        Assert.Equal(HostState.Playing, table.Host.State);
        Assert.All(table.ClientGames.Append(table.HostGame), g => Assert.Equal(Rules, g.LastSettings));
        Assert.All(table.Clients, c => Assert.Equal(Rules, c.Settings));
        Assert.Equal(Rules, table.Host.Settings);

        // Once the game runs, the lobby's settings are not shown any more.
        table.Host.ShowSettings(GameSettings.Classic);
        table.Pump();
        Assert.All(table.Clients, c => Assert.Equal(Rules, c.LobbySettings));
    }

    [Fact]
    public void APlayerWhoTakesTheirSeatAgainSetsUpTheGameWithTheSameSettings()
    {
        var table = new Table(clientCount: 2);
        table.Host.StartGame(321, Rules, null, null);
        table.Pump(rounds: 30);
        table.PlayTurn();

        table.ClientEnds[0].Disconnect(0);
        table.Pump();
        var back = table.Join();
        table.Pump(rounds: 60);
        Assert.Equal(ClientState.Playing, back.State);
        Assert.Equal(Rules, back.Settings);
        Assert.Equal(Rules, table.ClientGames.Last().LastSettings);
        table.PlayTurn();
        Assert.Equal(table.Host.Placements, back.Placements);
    }

    [Fact]
    public void AGuestWhoseGameCameOutInAnotherModeIsTurnedAway()
    {
        var table = new Table(clientCount: 2);
        table.ClientGames[1].IgnoresSettings = true;
        table.Host.StartGame(321, Rules, null, null);
        table.Pump(rounds: 30);

        Assert.Equal(ClientState.Rejected, table.Clients[1].State);
        Assert.Equal(Net.RejectReason.GameContentMismatch, table.Clients[1].Rejection!.Reason);
        Assert.Equal(ClientState.Playing, table.Clients[0].State);
        Assert.Equal(HostState.Playing, table.Host.State);
    }
}
