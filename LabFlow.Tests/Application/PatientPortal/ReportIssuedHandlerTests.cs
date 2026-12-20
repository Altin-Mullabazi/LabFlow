using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.Events;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;

namespace LabFlow.Tests.Application.PatientPortal;

public class ReportIssuedHandlerTests
{
    private const int PatientId = 42;
    private const int RequestId = 70;
    private static readonly DateTime Now = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
    private static readonly ReportIssued Event = new("RPT-2026-00001", RequestId, Now);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakePatientRepository _patients = new();
    private readonly FakeSmsSender _sms = new();

    public ReportIssuedHandlerTests()
    {
        _requests = new FakeAnalysisRequestRepository(_journal);
    }

    // No unit of work is given to the handler: it cannot save anything.
    private ReportIssuedHandler Handler() => new(_requests, _patients, _sms);

    private Patient Seed(bool phoneVerified, bool withRequest = true, bool withPatient = true)
    {
        if (withRequest)
        {
            _requests.Seed(AnalysisRequest.Create(PatientId, Now.AddDays(-1), "", [(11, Priority.Routine)]), RequestId, 701);
        }

        var patient = _patients.Seed(PatientId);
        if (phoneVerified) patient.VerifyPhone(Now.AddDays(-5));
        if (!withPatient) _patients.Saved.Clear();
        return patient;
    }

    [Fact]
    public async Task A_verified_phone_gets_exactly_one_SMS_with_the_notification_text()
    {
        var patient = Seed(phoneVerified: true);

        await Handler().Handle(Event);

        var sms = Assert.Single(_sms.Sent);
        Assert.Equal((patient.Phone, ReportIssuedHandler.NotificationText), (sms.To, sms.Message));
    }

    [Fact]
    public async Task An_unverified_phone_gets_no_SMS()
    {
        Seed(phoneVerified: false);

        await Handler().Handle(Event);

        Assert.Empty(_sms.Sent);
    }

    [Fact]
    public async Task A_missing_request_or_patient_sends_nothing_and_does_not_throw()
    {
        Seed(phoneVerified: true, withRequest: false);
        await Handler().Handle(Event);

        _patients.Saved.Clear();
        Seed(phoneVerified: true, withPatient: false);
        await Handler().Handle(Event);

        Assert.Empty(_sms.Sent);
    }

    [Fact]
    public async Task It_is_not_idempotent_each_handled_event_sends_an_SMS()
    {
        Seed(phoneVerified: true);
        var handler = Handler();

        await handler.Handle(Event);
        await handler.Handle(Event);

        Assert.Equal(2, _sms.Sent.Count);
    }

    [Fact]
    public void The_notification_text_is_short_ASCII_without_medical_details()
    {
        Assert.True(ReportIssuedHandler.NotificationText.Length <= 160);
        Assert.All(ReportIssuedHandler.NotificationText, c => Assert.InRange(c, ' ', '~'));
    }
}
