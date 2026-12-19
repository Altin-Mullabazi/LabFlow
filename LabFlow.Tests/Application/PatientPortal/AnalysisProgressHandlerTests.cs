using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;
using static LabFlow.Tests.Application.PatientPortal.TestRequests;

namespace LabFlow.Tests.Application.PatientPortal;

public class AnalysisProgressHandlerTests
{
    private const int RequestId = 70;
    private const int Cbc = 701;
    private const int Glucose = 702;

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisRequestRepository _requests;
    private readonly FakeAnalysisProgressQuery _progress = new();
    private readonly FakeUnitOfWork _unitOfWork;

    public AnalysisProgressHandlerTests()
    {
        _requests = new FakeAnalysisRequestRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _requests);
    }

    private AnalysisProgressHandler Handler() => new(_requests, _progress, _unitOfWork);

    private AnalysisRequest Seed(int itemCount = 2)
    {
        (int, Priority)[] items = itemCount == 1 ? [(11, Priority.Routine)] : [(11, Priority.Routine), (12, Priority.Urgent)];
        return _requests.Seed(AnalysisRequest.Create(42, Now.AddDays(-1), "", items), RequestId, Cbc, Glucose);
    }

    private static RequestedAnalysis Item(AnalysisRequest r, int id) => r.Items.Single(i => i.Id == id);

    private static AnalysisStarted Started(int id) => new(500, id, Now);

    private static ResultValidated ValidatedEvent(int id) => new(9000, 500, id, Now);

    [Fact]
    public async Task AnalysisStarted_moves_the_analysis_and_the_request_to_InProgress()
    {
        var request = Seed();
        _progress.Set(Cbc, ProcessingProgress.Processing);

        await Handler().Handle(Started(Cbc));

        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Cbc).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task ResultValidated_for_the_last_analysis_completes_the_request()
    {
        var request = Seed();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);
        _progress.Set(Glucose, ProcessingProgress.ResultValidated, ValidatedAt);

        await Handler().Handle(ValidatedEvent(Glucose));

        Assert.All(request.Items, i => Assert.Equal(RequestedAnalysisStatus.Completed, i.Status));
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Fact]
    public async Task With_one_of_two_analyses_validated_the_request_stays_InProgress()
    {
        var request = Seed();
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);
        _progress.Set(Glucose, ProcessingProgress.Processing);

        await Handler().Handle(ValidatedEvent(Cbc));

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Glucose).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public async Task The_status_comes_from_the_current_progress_not_from_the_event()
    {
        var request = Seed();
        // ResultValidated arrives, but Lab Processing now reports the analysis as processing again.
        _progress.Set(Cbc, ProcessingProgress.Processing);

        await Handler().Handle(ValidatedEvent(Cbc));

        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Cbc).Status);
    }

    [Fact]
    public async Task An_old_AnalysisStarted_processed_again_does_not_move_a_completed_analysis_back()
    {
        var request = Seed(itemCount: 1);
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt);
        await Handler().Handle(ValidatedEvent(Cbc));
        Assert.Equal(RequestStatus.Completed, request.Status);

        await Handler().Handle(Started(Cbc)); // stale event, replayed

        Assert.Equal(RequestedAnalysisStatus.Completed, Item(request, Cbc).Status);
        Assert.Equal(RequestStatus.Completed, request.Status);
    }

    [Fact]
    public async Task An_old_ResultValidated_does_not_complete_an_analysis_reopened_after_that_validation()
    {
        var request = Seed(itemCount: 1);
        request.ApplyProgress(Validated(Cbc));
        request.Reopen(Cbc, ValidatedAt.AddHours(1));
        _progress.Set(Cbc, ProcessingProgress.ResultValidated, ValidatedAt); // the validation before the reopening

        await Handler().Handle(ValidatedEvent(Cbc));

        Assert.Equal(RequestedAnalysisStatus.InProgress, Item(request, Cbc).Status);
        Assert.Equal(RequestStatus.InProgress, request.Status);
    }

    [Fact]
    public async Task An_unknown_requested_analysis_is_ignored_without_error()
    {
        Seed();

        await Handler().Handle(Started(999));
        await Handler().Handle(ValidatedEvent(999));

        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_progress.Calls);
    }

    [Fact]
    public async Task The_request_is_loaded_before_the_progress_is_read_and_saved_after()
    {
        Seed();
        var order = new List<string>();
        var progress = new OrderedProgressQuery(_progress, order);
        var requests = new OrderedRequestRepository(_requests, order);
        var unitOfWork = new OrderedUnitOfWork(_unitOfWork, order);

        await new AnalysisProgressHandler(requests, progress, unitOfWork).Handle(Started(Cbc));

        Assert.Equal(["Load", "Progress", "Save"], order);
    }

    [Fact]
    public void The_handlers_take_no_current_user()
    {
        foreach (var type in new[] { typeof(AnalysisProgressHandler), typeof(SampleReceivedHandler) })
        {
            Assert.All(type.GetConstructors().SelectMany(c => c.GetParameters()),
                p => Assert.NotEqual(typeof(ICurrentUser), p.ParameterType));
        }
    }

    private sealed class OrderedProgressQuery(IAnalysisProgressQuery inner, List<string> order) : IAnalysisProgressQuery
    {
        public Task<IReadOnlyList<ProgressItem>> GetProgress(IReadOnlyCollection<int> ids)
        {
            order.Add("Progress");
            return inner.GetProgress(ids);
        }
    }

    private sealed class OrderedRequestRepository(FakeAnalysisRequestRepository inner, List<string> order)
        : LabFlow.Application.PatientPortal.Ports.IAnalysisRequestRepository
    {
        public Task<AnalysisRequest?> GetById(int id) => inner.GetById(id);

        public Task<AnalysisRequest?> GetByRequestedAnalysisId(int requestedAnalysisId)
        {
            order.Add("Load");
            return inner.GetByRequestedAnalysisId(requestedAnalysisId);
        }

        public Task<IReadOnlyList<AnalysisRequest>> GetByRequestedAnalysisIds(IReadOnlyCollection<int> ids) =>
            inner.GetByRequestedAnalysisIds(ids);

        public Task<IReadOnlyList<AnalysisRequest>> FindOpenForPatient(int patientId, DateTime requestedSince) =>
            inner.FindOpenForPatient(patientId, requestedSince);

        public Task<IReadOnlyList<AnalysisRequest>> ListByPatient(int patientId, bool onlyOpen, int page, int pageSize) =>
            inner.ListByPatient(patientId, onlyOpen, page, pageSize);

        public Task<bool> ExistsForAnalysisType(int analysisTypeId) => inner.ExistsForAnalysisType(analysisTypeId);

        public Task Add(AnalysisRequest request) => inner.Add(request);
    }

    private sealed class OrderedUnitOfWork(FakeUnitOfWork inner, List<string> order) : LabFlow.Application.Shared.IUnitOfWork
    {
        public Task SaveChanges()
        {
            order.Add("Save");
            return inner.SaveChanges();
        }

        public Task InTransaction(Func<Task> action) => inner.InTransaction(action);
    }
}
