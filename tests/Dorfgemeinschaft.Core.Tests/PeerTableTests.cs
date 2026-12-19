using System.Linq;
using Dorfgemeinschaft.Net;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class PeerTableTests
{
    [Fact]
    public void PeersAreNumberedFromOneAndFoundBothWays()
    {
        var table = new PeerTable(capacity: 3);

        Assert.True(table.TryAdd(500, out var first));
        Assert.True(table.TryAdd(600, out var second));

        Assert.Equal(1, first);
        Assert.Equal(2, second);
        Assert.True(table.TryGetPeer(600, out var peer) && peer == 2);
        Assert.True(table.TryGetId(1, out var id) && id == 500);
        Assert.Equal(new ulong[] { 500, 600 }, table.Ids.OrderBy(x => x));
    }

    [Fact]
    public void KnownIdsZeroAndAFullTableAreRefused()
    {
        var table = new PeerTable(capacity: 2);
        Assert.True(table.TryAdd(1, out _));

        Assert.False(table.TryAdd(1, out _));
        Assert.False(table.TryAdd(0, out _));
        Assert.True(table.TryAdd(2, out _));
        Assert.False(table.TryAdd(3, out _));
        Assert.Equal(2, table.Count);
    }

    [Fact]
    public void NumbersAreNotReusedAfterSomeoneLeft()
    {
        var table = new PeerTable(capacity: 2);
        table.TryAdd(10, out var first);
        table.TryAdd(20, out _);

        Assert.True(table.Remove(first));
        Assert.False(table.Remove(first));
        Assert.False(table.TryGetPeer(10, out _));
        Assert.False(table.TryGetId(first, out _));

        // The same participant coming back is a new connection.
        Assert.True(table.TryAdd(10, out var again));
        Assert.Equal(3, again);
    }
}
