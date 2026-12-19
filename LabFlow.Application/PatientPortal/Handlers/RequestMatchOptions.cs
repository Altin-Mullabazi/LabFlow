namespace LabFlow.Application.PatientPortal.Handlers;

/// <summary>
/// How a received sample is matched to open analysis requests: a request matches when it was made at most
/// <see cref="WindowDays"/> days before the sample was collected. A plain class, so Application needs no
/// Microsoft.Extensions.Options; the composition root sets it from <c>Sample:RequestMatchWindowDays</c>.
/// </summary>
public sealed class RequestMatchOptions
{
    public int WindowDays { get; init; } = 3;
}
