using LabFlow.Application.Shared;

namespace LabFlow.Infrastructure.Shared;

/// <summary>The real clock. The only place that reads <see cref="DateTime.UtcNow"/> (DDD 0.2).</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
