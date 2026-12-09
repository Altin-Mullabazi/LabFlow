using LabFlow.Infrastructure.Shared;
using Xunit;

namespace LabFlow.Tests.Infrastructure.Shared;

public class SystemClockTests
{
    [Fact]
    public void UtcNow_returns_the_current_time_in_utc()
    {
        var before = DateTime.UtcNow;
        var now = new SystemClock().UtcNow;
        var after = DateTime.UtcNow;

        Assert.Equal(DateTimeKind.Utc, now.Kind);
        Assert.InRange(now, before, after);
    }
}
