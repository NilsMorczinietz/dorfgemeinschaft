using Dorfgemeinschaft.Protocol;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class ProtocolVersionTests
{
    [Fact]
    public void CurrentVersionIsCompatibleWithItself() =>
        Assert.True(ProtocolVersion.IsCompatible(ProtocolVersion.Current));

    [Fact]
    public void DifferentVersionIsRejected() =>
        Assert.False(ProtocolVersion.IsCompatible(ProtocolVersion.Current + 1));
}
