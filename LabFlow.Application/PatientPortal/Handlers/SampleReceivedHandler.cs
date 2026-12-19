using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Domain.LabProcessing.Events;

namespace LabFlow.Application.PatientPortal.Handlers;

/// <summary>
/// Marks the patient's requested analyses as SampleReceived when Lab Processing receives a sample of the type they need
/// (DDD 1.10). The event is only a trigger: the handler recomputes from the current state, so running it again changes
/// nothing. It runs after the sample was saved, in its own scope, without a current user.
/// Public (not internal, unlike DDD 1.9) because it is registered from the Api composition root, outside this assembly.
/// </summary>
public sealed class SampleReceivedHandler : IEventHandler<SampleReceived>
{
    private readonly IAnalysisRequestRepository _requests;
    private readonly IAnalysisTypeRepository _analysisTypes;
    private readonly IUnitOfWork _unitOfWork;
    private readonly RequestMatchOptions _options;

    public SampleReceivedHandler(
        IAnalysisRequestRepository requests,
        IAnalysisTypeRepository analysisTypes,
        IUnitOfWork unitOfWork,
        RequestMatchOptions options)
    {
        _requests = requests;
        _analysisTypes = analysisTypes;
        _unitOfWork = unitOfWork;
        _options = options;
    }

    public async Task Handle(SampleReceived e)
    {
        ArgumentNullException.ThrowIfNull(e);

        var since = e.CollectionDate.AddDays(-_options.WindowDays);
        var requests = await _requests.FindOpenForPatient(e.PatientId, since);
        if (requests.Count == 0)
        {
            return;
        }

        var typeIds = requests.SelectMany(r => r.Items).Select(i => i.AnalysisTypeId).Distinct().ToList();
        var matching = (await _analysisTypes.GetByIds(typeIds))
            .Where(t => string.Equals(t.RequiredSampleType, e.SampleType?.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Id)
            .ToList();

        foreach (var request in requests)
        {
            request.MarkSampleReceived(matching);
        }

        await _unitOfWork.SaveChanges();
    }
}
