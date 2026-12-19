using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;
using static LabFlow.Tests.Application.PatientPortal.TestRequests;

namespace LabFlow.Tests.Application.PatientPortal;

public class SampleReceivedHandlerTests
{
    private const int PatientId = 42;
    private const int OtherPatientId = 43;
    private const int BloodType = 11;
    private const int UrineType = 12;

    private static readonly DateTime CollectedAt = new(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakeAnalysisTypeRepository _types = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private int _nextId = 70;

    public SampleReceivedHandlerTests()
    {
        _requests = new FakeAnalysisRequestRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _requests);
        _types.Seed(BloodType, "CBC", "Blood");
        _types.Seed(UrineType, "URI", "Urine");
    }

    private SampleReceivedHandler Handler(int windowDays = 3) =>
        new(_requests, _types, _unitOfWork, new RequestMatchOptions { WindowDays = windowDays });

    private static SampleReceived Received(string sampleType = "Blood", int patientId = PatientId) =>
        new(5, patientId, sampleType, CollectedAt, CollectedAt.AddHours(1));

    /// <summary>A request with a Blood and a Urine analysis; the analysis ids are id*10+1 and id*10+2.</summary>
    private AnalysisRequest Seed(DateTime requestDate, int patientId = PatientId)
    {
        var id = _nextId++;
        var request = AnalysisRequest.Create(patientId, requestDate, "", [(BloodType, Priority.Routine), (UrineType, Priority.Routine)]);
        return _requests.Seed(request, id, id * 10 + 1, id * 10 + 2);
    }

    private static RequestedAnalysisStatus StatusOf(AnalysisRequest request, int typeId) =>
        request.Items.Single(i => i.AnalysisTypeId == typeId).Status;

    [Fact]
    public async Task A_request_inside_the_window_gets_its_matching_analysis_marked_SampleReceived()
    {
        var request = Seed(CollectedAt.AddDays(-1));

        await Handler().Handle(Received());

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(request, BloodType));
        Assert.Equal(RequestedAnalysisStatus.Requested, StatusOf(request, UrineType)); // another sample type
        Assert.Equal(RequestStatus.Registered, request.Status);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task The_sample_type_is_compared_ignoring_case()
    {
        var request = Seed(CollectedAt.AddDays(-1));

        await Handler().Handle(Received(" bLOOD "));

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(request, BloodType));
    }

    [Fact]
    public async Task A_request_made_exactly_at_the_window_start_matches_and_an_older_one_is_not_touched()
    {
        var atStart = Seed(CollectedAt.AddDays(-3));
        var older = Seed(CollectedAt.AddDays(-3).AddMinutes(-1));

        await Handler().Handle(Received());

        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(atStart, BloodType));
        Assert.Equal(RequestedAnalysisStatus.Requested, StatusOf(older, BloodType));
    }

    [Fact]
    public async Task Another_patients_request_is_not_touched()
    {
        var other = Seed(CollectedAt.AddDays(-1), OtherPatientId);

        await Handler().Handle(Received());

        Assert.All(other.Items, i => Assert.Equal(RequestedAnalysisStatus.Requested, i.Status));
    }

    [Fact]
    public async Task Cancelled_and_completed_requests_are_not_touched()
    {
        var cancelled = Seed(CollectedAt.AddDays(-1));
        cancelled.Cancel();
        var completed = Seed(CollectedAt.AddDays(-1));
        completed.ApplyProgress(Validated(completed.Items.Select(i => i.Id).ToArray()));
        var open = Seed(CollectedAt.AddDays(-1));

        await Handler().Handle(Received());

        Assert.All(cancelled.Items, i => Assert.Equal(RequestedAnalysisStatus.Cancelled, i.Status));
        Assert.All(completed.Items, i => Assert.Equal(RequestedAnalysisStatus.Completed, i.Status));
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(open, BloodType));
    }

    [Fact]
    public async Task Running_twice_gives_the_same_result()
    {
        var request = Seed(CollectedAt.AddDays(-1));

        await Handler().Handle(Received());
        var first = request.Items.Select(i => i.Status).ToList();
        await Handler().Handle(Received());

        Assert.Equal(first, request.Items.Select(i => i.Status));
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(request, BloodType));
    }

    [Fact]
    public async Task The_window_size_comes_from_the_options()
    {
        var fiveDaysOld = Seed(CollectedAt.AddDays(-5));

        await Handler(windowDays: 3).Handle(Received());
        Assert.Equal(RequestedAnalysisStatus.Requested, StatusOf(fiveDaysOld, BloodType));

        await Handler(windowDays: 7).Handle(Received());
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, StatusOf(fiveDaysOld, BloodType));
    }

    [Fact]
    public async Task Without_open_requests_nothing_happens_and_nothing_fails()
    {
        await Handler().Handle(Received(patientId: 999));

        Assert.Empty(_types.GetByIdsCalls);
    }

    [Fact]
    public async Task The_analysis_types_of_all_requests_are_read_in_one_call()
    {
        Seed(CollectedAt.AddDays(-1));
        Seed(CollectedAt.AddDays(-2));

        await Handler().Handle(Received());

        Assert.Equal([BloodType, UrineType], Assert.Single(_types.GetByIdsCalls).Order());
    }
}
