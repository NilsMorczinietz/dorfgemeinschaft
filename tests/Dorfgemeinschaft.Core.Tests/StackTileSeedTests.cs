using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class StackTileSeedTests
{
    [Fact]
    public void IsTheSameForTheSameGameState()
    {
        Assert.Equal(StackTileSeed.Of(1443078996, 66, 2540, 3), StackTileSeed.Of(1443078996, 66, 2540, 3));
    }

    [Fact]
    public void FollowsEveryInput()
    {
        var seed = StackTileSeed.Of(1443078996, 66, 2540, 3);
        Assert.NotEqual(seed, StackTileSeed.Of(1443078997, 66, 2540, 3));
        Assert.NotEqual(seed, StackTileSeed.Of(1443078996, 67, 2540, 3));
        Assert.NotEqual(seed, StackTileSeed.Of(1443078996, 66, 2550, 3));
        Assert.NotEqual(seed, StackTileSeed.Of(1443078996, 66, 2540, 2));
    }

    [Fact]
    public void NeverChanges()
    {
        // Saved games are rebuilt by placing their tiles again: a different formula would stop them at the special tile.
        var expected = new StateHash().Add(1443078996).Add(66).Add(2540).Add(3).Value;
        Assert.Equal(expected, StackTileSeed.Of(1443078996, 66, 2540, 3));
        // FNV-1a over sixteen zero bytes, computed independently.
        Assert.Equal(1768495365, StackTileSeed.Of(0, 0, 0, 0));
    }
}
