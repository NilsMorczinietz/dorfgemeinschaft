using System.Linq;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>The statistics in the session: the host counts every placement for its player and tells everyone at the end.</summary>
public partial class SessionTests
{
    [Fact]
    public void AtTheEndEveryoneGetsTheHostsCountOfTilesAndPoints()
    {
        var table = GroupTable("Anna", "Ben");
        table.Start();
        for (var turn = 0; turn < 7; turn++)
        {
            table.PlayTurn();
        }

        Assert.Equal(new[] { "Player", "Anna", "Ben", "Player", "Anna", "Ben", "Player" }, table.Host.Placers);
        Assert.All(table.Clients, c => Assert.Equal(table.Host.Placers, c.Placers));
        Assert.All(table.Clients, c => Assert.Empty(c.FinalTally));

        table.Host.EndGame(score: table.Host.Placements[^1].Score);
        table.Pump();

        var tally = table.Host.Tally;
        Assert.Equal(new[] { ("Player", 3), ("Anna", 2), ("Ben", 2) }, tally.Select(t => (t.Name, t.Tiles)));
        Assert.Equal(table.Host.Placements[^1].Score, tally.Sum(t => t.Points));
        Assert.All(table.Clients, c => Assert.Equal(tally, c.FinalTally));
    }

    [Fact]
    public void AContinuedGameCountsTheSavedPlacementsForWhoPlacedThem()
    {
        var first = GroupTable("Anna");
        var group = GroupTests.Sample(moves: 0);
        first.Host.StartGame(500, GameSettings.Classic, StartOf(group), null);
        first.Pump(rounds: 30);
        for (var turn = 0; turn < 4; turn++)
        {
            first.PlayTurn();
        }

        var saved = first.Host.Placements.ToList();
        Assert.Equal(new[] { "Player", "Anna", "Player", "Anna" }, first.Host.Placers);

        // The next evening Ben hosts, with Dora; who placed the saved part comes from the group.
        var second = GroupTable("Dora");
        second.Host.StartGame(500, GameSettings.Classic, StartOf(group, saved.Count), saved, new[] { "Nils", "Anna", "Nils", "Anna" });
        second.Pump(rounds: 80);
        Assert.Equal(4, second.Host.RestoredMoves);
        second.PlayTurn();
        second.PlayTurn();

        Assert.Equal(new[] { "Nils", "Anna", "Nils", "Anna", "Player", "Dora" }, second.Host.Placers);
        Assert.Equal(new[] { "", "", "", "", "Player", "Dora" }, second.Clients[0].Placers);

        second.Host.EndGame(score: second.Host.Placements[^1].Score);
        second.Pump();
        Assert.Equal(new[] { ("Nils", 2), ("Anna", 2), ("Player", 1), ("Dora", 1) }, second.Host.Tally.Select(t => (t.Name, t.Tiles)));
        Assert.Equal(second.Host.Tally, second.Clients[0].FinalTally);
    }
}
