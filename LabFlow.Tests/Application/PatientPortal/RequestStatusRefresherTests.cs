using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;
using static LabFlow.Tests.Application.PatientPortal.TestRequests;

namespace LabFlow.Tests.Application.PatientPortal;

/// <summary>
/// <c>RequestStatusRefresher</c> is internal, so it is exercised through its only caller,
/// <see cref="AnalysisRequestService.RecalculateRequestStatus"/>, with the Lab Processing progress faked.
/// </summary>
public class RequestStatusRefresherTests
{
    private const int PatientId = 42;
    private const int RequestId = 70;
    private const int Cbc = 701;
    private const int Glucose = 702;

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakeAnalysisProgressQuery _progress = new();
    private readonly FakeUnitOfWork _unitOfWork;

    public RequestStatusRefresherTests()
    {
        _requests = new FakeAnalysisRequestRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _requests);
    }

    private Task Refresh() =>
        new AnalysisRequestService(_requests, new FakeAnalysisTypeRepository(), new FakeReportRepository(),
                new FakePatientRepository(), _progress, _unitOfWork, new FixedClock(Now),
                FakeCurrentUser.Staff(30, Roles.LabEmployee), new FakeAuditLog(_journal))
            .RecalculateRequestStatus(RequestId);

    private AnalysisRequest SeedSingle() =>
        _requests.Seed(AnalysisRequest.Create(PatientId, Now.AddDays(-1), "", [(11, Priority.Routine)]), RequestId, Cbc);

    private AnalysisRequest SeedPair() =>
        _requests.Seed(AnalysisRequest.Create(PatientId, Now.AddDays(-1), "", [(11, Priority.Routine), (12, Priority.Routine)]),
            RequestId, Cbc, Glucose);

    [Theory]
    [InlineData(ProcessingProgress.NoProcess, RequestedAnalysisStatus.Requested, RequestStatus.Registered)]
    [InlineData(ProcessingProgress.Assigned, RequestedAnalysisStatus.Requested, RequestStatus.Registered)]
    [InlineData(ProcessingProgress.Processing, RequestedAnalysisStatus.InProgress, RequestStatus.InProgress)]
    [InlineData(ProcessingProgress.ResultEntered, RequestedAnalysisStatus.InProgress, RequestStatus.InProgress)]
    [InlineData(ProcessingProgress.ResultRejected, RequestedAnalysisStatus.InProgress, RequestStatus.InProgress)]
    [InlineData(ProcessingProgress.ResultValidated, RequestedAnalysisStatus.Completed, RequestStatus.Completed)]
    public async Task Every_processing_progress_maps_to_the_analysis_progress_of_the_same_name(
        ProcessingProgress progress, RequestedAnalysisStatus expectedItem, RequestStatus expectedRequest)
    {
        var request = SeedSingle();
        _progress.Set(Cbc, progress, progress == ProcessingProgress.ResultValidated ? ValidatedAt : null);

        await Refresh();

        Assert.Equal(expectedItem, request.Items.Single().Status);
        Assert.Equal(expectedRequest, request.Status);
    }

    [Fact]
    public void The_two_progress_enums_have_the_same_names()
    {
        Assert.Equal(Enum.GetNames<ProcessingProgress>(), Enum.GetNames<AnalysisProgress>());
    }

    [Fact]
    public async Task ChangedAt_is_passed_through_so_only_a_validation_after_the_reopening_completes_the_analysis()
    {
        var request = SeedSingle();
        request.ApplyProgress(Validated(Cbc));
        var reopenedAt = ValidatedAt.AddHours(1);
        request.Reopen(Cbc, reopenedAt);

        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt); // the old validation
        await Refresh();
        Assert.Equal(RequestedAnalysisStatus.InProgress, request.Items.Single().Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);

        _progress.Set(Cbc, ProcessingProgress.ResultValidated, reopenedAt.AddMinutes(5)); // a new validation
        await Refresh();
        Assert.Equal(RequestedAnalysisStatus.Completed, request.Items.Single().Status);
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Fact]
    public async Task A_cancelled_request_is_left_unchanged_and_its_progress_is_not_read()
    {
        var request = SeedPair();
        request.Cancel();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);
        _progress.Set(Glucose, ProcessingProgress.Processing);

        await Refresh();

        Assert.Equal(RequestStatus.Cancelled, request.Status);
        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Cancelled, i.Status));
        Assert.Empty(_progress.Calls);
    }

    [Fact]
    public async Task Only_the_active_analyses_are_read_in_one_call()
    {
        var request = SeedPair();
        request.CancelItem(Glucose);
        _progress.Set(Cbc, ProcessingProgress.Processing);

        await Refresh();

        Assert.Equal([Cbc], Assert.Single(_progress.Calls));
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }
}
