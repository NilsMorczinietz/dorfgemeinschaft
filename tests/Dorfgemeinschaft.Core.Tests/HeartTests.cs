using System;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>The rules of the hearts by themselves: what they are worth, the shared stock and the group's path.</summary>
public class HeartTests
{
    [Theory]
    [InlineData(HeartKind.Red, 0, 0)]
    [InlineData(HeartKind.Red, 1, 20)]
    [InlineData(HeartKind.Red, 6, 120)]
    [InlineData(HeartKind.Gold, 3, 120)]
    [InlineData(HeartKind.Gold, 6, 240)]
    [InlineData(HeartKind.None, 6, 0)]
    [InlineData(HeartKind.Red, -1, 0)]
    [InlineData(HeartKind.Gold, 7, 240)]
    public void AHeartIsWorthItsMatchingEdges(HeartKind kind, int edges, int points) => Assert.Equal(points, HeartValue.Of(kind, edges));

    [Fact]
    public void TheMostAllHeartsBringIsEveryHeartWithAllItsEdges()
    {
        Assert.Equal(HeartValue.MaxTotal, (HeartStock.MaxRed * HeartValue.Of(HeartKind.Red, 6)) + (HeartStock.MaxGold * HeartValue.Of(HeartKind.Gold, 6)));
        Assert.Equal(new HeartStock(HeartStock.MaxRed, HeartStock.MaxGold), HeartPath.StockAt(int.MaxValue));
        Assert.False(HeartValue.IsDefined((HeartKind)3));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 0, 0)]
    [InlineData(5, 1, 0)]
    [InlineData(14, 1, 0)]
    [InlineData(15, 2, 0)]
    [InlineData(30, 3, 0)]
    [InlineData(49, 3, 0)]
    [InlineData(50, 3, 1)]
    public void ThePathGivesItsHeartsAtItsStages(int steps, int red, int gold) => Assert.Equal(new HeartStock(red, gold), HeartPath.StockAt(steps));

    [Fact]
    public void EachFullThousandPointsIsAStep()
    {
        Assert.Equal(new[] { 0, 0, 1, 1, 8, 0 }, new[] { 0, 999, 1_000, 1_999, 8_840, -5_000 }.Select(HeartPath.StepsFor));
        Assert.Equal(12, HeartPath.Advance(4, 8_840));
        Assert.Equal(int.MaxValue, HeartPath.Advance(int.MaxValue, int.MaxValue));

        Assert.Equal(5, HeartPath.Next(0)!.Value.Steps);
        Assert.Equal(15, HeartPath.Next(5)!.Value.Steps);
        Assert.Equal(HeartKind.Gold, HeartPath.Next(49)!.Value.Kind);
        Assert.Null(HeartPath.Next(50));
        Assert.Equal(HeartPath.Stages.OrderBy(s => s.Steps), HeartPath.Stages);
    }

    [Fact]
    public void TheKeyGoesRoundWhatTheStockHas()
    {
        static HeartKind[] Round(HeartStock stock)
        {
            var kinds = new HeartKind[4];
            var current = HeartKind.None;
            for (var i = 0; i < kinds.Length; i++)
            {
                kinds[i] = current = stock.Next(current);
            }

            return kinds;
        }

        Assert.Equal(new[] { HeartKind.None, HeartKind.None, HeartKind.None, HeartKind.None }, Round(HeartStock.None));
        Assert.Equal(new[] { HeartKind.Red, HeartKind.None, HeartKind.Red, HeartKind.None }, Round(new HeartStock(2, 0)));
        Assert.Equal(new[] { HeartKind.Gold, HeartKind.None, HeartKind.Gold, HeartKind.None }, Round(new HeartStock(0, 1)));
        Assert.Equal(new[] { HeartKind.Red, HeartKind.Gold, HeartKind.None, HeartKind.Red }, Round(new HeartStock(3, 1)));

        // The heart in hand was the last one and somebody's placement took it: on to what there is.
        Assert.Equal(HeartKind.None, HeartStock.None.Next(HeartKind.Red));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(4, 0)]
    [InlineData(0, 2)]
    [InlineData(0, -1)]
    public void ImpossibleStocksAreRefused(int red, int gold)
    {
        Assert.False(HeartStock.IsValid(red, gold));
        Assert.Throws<ArgumentOutOfRangeException>(() => new HeartStock(red, gold));
    }

    [Fact]
    public void TheTableCountsWhatIsLeftAndWhatLies()
    {
        var table = new HeartTable();
        table.Begin(new HeartStock(1, 1));
        Assert.True(table.TryTake(GroupTests.Move(1)));
        Assert.True(table.TryTake(GroupTests.Move(2).WithHeart(HeartKind.Red)));
        Assert.False(table.TryTake(GroupTests.Move(3).WithHeart(HeartKind.Red)));
        Assert.False(table.TryTake(GroupTests.Move(3).WithHeart((HeartKind)9)));
        Assert.True(table.TryTake(GroupTests.Move(4).WithHeart(HeartKind.Gold)));

        Assert.Equal(HeartStock.None, table.Left);
        Assert.Equal(new[] { (2, -2, HeartKind.Red), (4, -4, HeartKind.Gold) }, table.Placed.Select(h => (h.Q, h.R, h.Kind)));
        Assert.Equal((3 * 20) + (2 * 40), table.Points((q, _) => q == 2 ? 3 : 2));

        table.Begin(new HeartStock(2, 0));
        Assert.Empty(table.Placed);
        Assert.Equal(new HeartStock(2, 0), table.Left);
        Assert.True(HeartTable.Fits(new HeartStock(1, 0), new[] { GroupTests.Move(1).WithHeart(HeartKind.Red) }));
        Assert.False(HeartTable.Fits(HeartStock.None, new[] { GroupTests.Move(1).WithHeart(HeartKind.Red) }));
    }

    [Fact]
    public void AHeartIsPartOfAPlacement()
    {
        var plain = GroupTests.Move(3);
        Assert.Equal(HeartKind.None, plain.Heart);
        Assert.NotEqual(plain, plain.WithHeart(HeartKind.Red));
        Assert.NotEqual(plain.WithHeart(HeartKind.Gold), plain.WithHeart(HeartKind.Red));
        Assert.Equal(plain, plain.WithHeart(HeartKind.Red).WithHeart(HeartKind.None));
    }

    [Fact]
    public void HeartsOutOfRangeAreNoMessages()
    {
        // The heart is the last byte of a request, a confirmed placement and a preview.
        foreach (var message in new NetMessage[]
        {
            new PlaceRequestMessage(1, 2, 3, 4, HeartKind.Gold),
            new PlaceConfirmedMessage(0, 1, GroupTests.Move(1).WithHeart(HeartKind.Gold)),
            new PreviewMessage(1, true, 2, 3, 4, HeartKind.Gold),
        })
        {
            var packet = MessageCodec.Encode(message);
            Assert.True(MessageCodec.TryDecode(packet, out _));
            Assert.Equal((byte)HeartKind.Gold, packet[packet.Length - 1]);
            packet[packet.Length - 1] = 3;
            Assert.False(MessageCodec.TryDecode(packet, out _));
        }

        // The stock: red, then gold.
        var start = MessageCodec.Encode(new StartGameMessage(1, 2, GameSettings.Classic, catchUp: false, new HeartStock(3, 1)));
        Assert.True(MessageCodec.TryDecode(start, out var decoded));
        Assert.Equal(new HeartStock(3, 1), Assert.IsType<StartGameMessage>(decoded).Hearts);
        foreach (var offset in new[] { 1, 2 })
        {
            var broken = (byte[])start.Clone();
            broken[broken.Length - offset]++;
            Assert.False(MessageCodec.TryDecode(broken, out _));
        }

        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(new GameOverMessage(5, Array.Empty<Session.PlayerTally>(), 0, HeartValue.MaxTotal)), out _));
        var over = MessageCodec.Encode(new GameOverMessage(5, Array.Empty<Session.PlayerTally>(), 0, HeartValue.MaxTotal));
        over[over.Length - 4]++;
        Assert.False(MessageCodec.TryDecode(over, out _));
    }

    [Fact]
    public void HeartsAreOnUnlessTheHostSwitchesThemOff()
    {
        Assert.True(GameSettings.Classic.UsesHearts);
        var off = GameSettings.Classic.WithHearts(false);
        Assert.False(off.UsesHearts);
        Assert.Equal("classic 201=0", off.Describe());
        Assert.False(off.WithMode(SharedMode.Hard).UsesHearts);
        Assert.False(off.WithMode(SharedMode.Custom, GameSettings.ForMode(SharedMode.Custom)).UsesHearts);

        // Not only a matter of display: another game's look does not switch them.
        Assert.False(off.WithDisplayOf(GameSettings.Classic).UsesHearts);
    }
}
