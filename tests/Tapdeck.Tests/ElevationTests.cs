using Tapdeck.App.Platform;

namespace Tapdeck.Tests;

public class ElevationTests
{
    [Fact]
    public void Reads_own_integrity_level()
    {
        Assert.True(Elevation.Current is IntegrityLevel.Medium or IntegrityLevel.High or IntegrityLevel.System);
        Assert.Equal(Elevation.Current, Elevation.GetIntegrity(Environment.ProcessId));
    }

    [Fact]
    public void Unknown_for_a_process_that_does_not_exist()
    {
        Assert.Equal(IntegrityLevel.Unknown, Elevation.GetIntegrity(int.MaxValue - 1));
    }
}
