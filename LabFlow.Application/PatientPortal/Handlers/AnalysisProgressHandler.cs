using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared;
using LabFlow.Domain.LabProcessing.Events;

namespace LabFlow.Application.PatientPortal.Handlers;

/// <summary>
/// Keeps the status of an analysis request in step with Lab Processing (DDD 1.10, D3/D4/D9). The event is only a
/// trigger: the request is loaded first, then the current progress is read from <see cref="IAnalysisProgressQuery"/>
/// and applied, and the save checks the version loaded. A change to the request in between makes the save fail with a
/// ConcurrencyException, which is left to the publisher to retry from fresh state; nothing is set from the event itself.
/// Public (not internal, unlike DDD 1.9) because it is registered from the Api composition root, outside this assembly.
/// </summary>
public sealed class AnalysisProgressHandler : IEventHandler<AnalysisStarted>, IEventHandler<ResultValidated>
{
    private readonly IAnalysisRequestRepository _requests;
    private readonly IAnalysisProgressQuery _progress;
    private readonly IUnitOfWork _unitOfWork;

    public AnalysisProgressHandler(IAnalysisRequestRepository requests, IAnalysisProgressQuery progress, IUnitOfWork unitOfWork)
    {
        _requests = requests;
        _progress = progress;
        _unitOfWork = unitOfWork;
    }

    public Task Handle(AnalysisStarted e) => Refresh(e.RequestedAnalysisId);

    public Task Handle(ResultValidated e) => Refresh(e.RequestedAnalysisId);

    private async Task Refresh(int requestedAnalysisId)
    {
        var request = await _requests.GetByRequestedAnalysisId(requestedAnalysisId); // loads version v
        if (request is null)
        {
            return;
        }

        await RequestStatusRefresher.Refresh(request, _progress); // reads Lab Processing after the load
        await _unitOfWork.SaveChanges(); // ... WHERE version = v; no UPDATE when nothing changed
    }
}
