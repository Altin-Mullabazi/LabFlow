using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Domain.PatientPortal.Events;

namespace LabFlow.Application.PatientPortal.Handlers;

/// <summary>
/// Tells the patient by SMS that a report is ready (DDD 1.10), only if the phone is verified. It writes nothing to the
/// database and is NOT idempotent (DDD 0.5.2): it has no retry logic and no SaveChanges, and running it twice sends two
/// messages. A lost SMS is an accepted V1 risk; staff can send it again with <c>ReportService.ResendReportNotification</c>.
/// It runs after the report was saved, in its own scope, without a current user.
/// Public because it is registered from the Api composition root.
/// </summary>
public sealed class ReportIssuedHandler : IEventHandler<ReportIssued>
{
    /// <summary>No medical details; ASCII only, so the SMS stays one segment.</summary>
    public const string NotificationText =
        "LabFlow: rezultatet e analizave tuaja jane gati. Hyni ne portal ose kontaktoni laboratorin.";

    private readonly IAnalysisRequestRepository _requests;
    private readonly IPatientRepository _patients;
    private readonly ISmsSender _sms;

    public ReportIssuedHandler(IAnalysisRequestRepository requests, IPatientRepository patients, ISmsSender sms)
    {
        _requests = requests;
        _patients = patients;
        _sms = sms;
    }

    public async Task Handle(ReportIssued e)
    {
        ArgumentNullException.ThrowIfNull(e);

        var request = await _requests.GetById(e.RequestId);
        if (request is null)
        {
            return;
        }

        var patient = await _patients.GetById(request.PatientId);
        if (patient is null || !patient.IsPhoneVerified)
        {
            return;
        }

        await _sms.Send(patient.Phone, NotificationText);
    }
}
