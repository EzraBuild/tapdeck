using Tapdeck.Core.Protocol;

namespace Tapdeck.Tests;

public class ProtocolInfoTests
{
    [Fact]
    public void Version_is_one()
    {
        Assert.Equal(1, ProtocolInfo.Version);
    }
}
