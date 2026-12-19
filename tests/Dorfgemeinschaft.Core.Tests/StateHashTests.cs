using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class StateHashTests
{
    [Fact]
    public void ValuesAreStableAcrossRunsAndPlatforms()
    {
        // Fixed expectations: a change here would make old and new mod versions disagree.
        Assert.Equal(unchecked((int)2166136261), new StateHash().Value);
        Assert.Equal(unchecked((int)0x4B95F515), new StateHash().Add(0).Value);
        // Length 1 as four little-endian bytes, then "a"; reference value computed independently.
        Assert.Equal(unchecked((int)0x2C6A20FF), new StateHash().Add("a").Value);
    }

    [Fact]
    public void OrderAndBoundariesMatter()
    {
        Assert.NotEqual(new StateHash().Add(1).Add(2).Value, new StateHash().Add(2).Add(1).Value);
        Assert.NotEqual(new StateHash().Add("ab").Add("c").Value, new StateHash().Add("a").Add("bc").Value);
        Assert.NotEqual(new StateHash().Add(true).Value, new StateHash().Add(false).Value);
        Assert.Equal(new StateHash().Add((string?)null).Value, new StateHash().Add(string.Empty).Value);
    }

    [Fact]
    public void SetsIgnoreOrderButNotContent()
    {
        Assert.Equal(StateHash.OfSet(new[] { "reward:a=2", "reward:b=0" }), StateHash.OfSet(new[] { "reward:b=0", "reward:a=2" }));
        Assert.NotEqual(StateHash.OfSet(new[] { "reward:a=2" }), StateHash.OfSet(new[] { "reward:a=1" }));
        Assert.NotEqual(StateHash.OfSet(new[] { "x" }), StateHash.OfSet(new[] { "x", "x" }));
        Assert.NotEqual(StateHash.OfSet(System.Array.Empty<string>()), new StateHash().Value);
    }
}
