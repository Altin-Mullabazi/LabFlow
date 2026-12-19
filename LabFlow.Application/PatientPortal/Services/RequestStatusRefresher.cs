using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// Brings the status of a loaded analysis request up to date with the processing progress reported by Lab Processing
/// (read through <see cref="IAnalysisProgressQuery"/>, rule M2). It only changes the aggregate: no authorization,
/// no audit and no save, which stay with the caller. Callers load the request first and read the progress after it,
/// so the progress is never older than the request it is applied to.
/// </summary>
internal static class RequestStatusRefresher
{
    public static async Task Refresh(AnalysisRequest request, IAnalysisProgressQuery progressQuery)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(progressQuery);

        // A cancelled request is final and a request without active analyses has nothing to update.
        var ids = request.ActiveItemIds;
        if (request.Status == RequestStatus.Cancelled || ids.Count == 0)
        {
            return;
        }

        var items = await progressQuery.GetProgress(ids);
        var progress = items.ToDictionary(
            i => i.RequestedAnalysisId,
            i => new ProgressInfo(ToAnalysisProgress(i.Progress), i.ChangedAt));

        request.ApplyProgress(progress);
    }

    /// <summary>Same names on both sides; the Patient Portal domain does not know the Lab Processing enum.</summary>
    private static AnalysisProgress ToAnalysisProgress(ProcessingProgress progress) => progress switch
    {
        ProcessingProgress.NoProcess => AnalysisProgress.NoProcess,
        ProcessingProgress.Assigned => AnalysisProgress.Assigned,
        ProcessingProgress.Processing => AnalysisProgress.Processing,
        ProcessingProgress.ResultEntered => AnalysisProgress.ResultEntered,
        ProcessingProgress.ResultValidated => AnalysisProgress.ResultValidated,
        ProcessingProgress.ResultRejected => AnalysisProgress.ResultRejected,
        _ => throw new ArgumentOutOfRangeException(nameof(progress), progress, "Unknown processing progress.")
    };
}
