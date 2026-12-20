using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;
using LabFlow.Tests.Application.Shared.Auth;
using Xunit;

namespace LabFlow.Tests.Application.LabProcessing;

public class ResultServiceTests
{
    private const int PatientId = 42;
    private const int SampleId = 5;
    private const int RequestedAnalysisId = 11;
    private const int Recorder = 20;
    private const int Validator = 21;
    private const int LabEmployeeId = 30;
    private const int ProcessId = 70;
    private const int ResultId = 900;

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeAnalysisProcessRepository _processes;
    private readonly FakeStaffAccountGateway _accounts = new();
    private readonly FakeRequestedAnalysisQuery _requestedAnalyses = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly FakeEventPublisher _events;

    public ResultServiceTests()
    {
        _processes = new FakeAnalysisProcessRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _processes);
        _audit = new FakeAuditLog(_journal);
        _events = new FakeEventPublisher(_journal);

        _accounts.Add(Recorder, "recorder@labflow.test", "pw", Roles.Technician);
        _accounts.Add(Validator, "validator@labflow.test", "pw", Roles.Technician);
        _accounts.Add(LabEmployeeId, "lab@labflow.test", "pw", Roles.LabEmployee);
        _requestedAnalyses.Add(RequestedAnalysisId, PatientId, "Blood", RequestedAnalysisStatusInfo.InProgress);
    }

    private ResultService Service(ICurrentUser user) =>
        new(_processes, _accounts, _requestedAnalyses, _events, _unitOfWork, new FixedClock(Now), user, _audit);

    private ResultService AsTechnician(int employeeId) => Service(FakeCurrentUser.Staff(employeeId, Roles.Technician));

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        Roles.LabEmployee => FakeCurrentUser.Staff(LabEmployeeId, Roles.LabEmployee),
        _ => FakeCurrentUser.Staff(Validator, who)
    };

    public static TheoryData<string> NotTechnicians => new(Roles.LabEmployee, Roles.Administrator, "Patient", "Anonymous");

    private AnalysisProcess SeedProcessing(int id = ProcessId, int employeeId = Recorder, int requestedAnalysisId = RequestedAnalysisId)
    {
        var process = AnalysisProcess.Assign(SampleId, requestedAnalysisId, employeeId);
        process.Start(employeeId, Now.AddHours(-1));
        process.ClearEvents();
        return _processes.Seed(process, id);
    }

    private AnalysisProcess SeedCompleted(
        int id = ProcessId, int resultId = ResultId, int employeeId = Recorder, int requestedAnalysisId = RequestedAnalysisId)
    {
        var process = AnalysisProcess.Assign(SampleId, requestedAnalysisId, employeeId);
        process.Start(employeeId, Now.AddHours(-1));
        process.RecordResult(employeeId, "5.4", "mmol/L", "3.9-5.6", "Normal", Now.AddMinutes(-30));
        process.ClearEvents();
        return _processes.Seed(process, id, resultId);
    }

    private void AssertNothingSaved()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_events.Published);
    }

    // RecordResult

    [Fact]
    public async Task RecordResult_records_completes_the_process_and_audits_the_new_result_in_one_transaction()
    {
        var process = SeedProcessing();

        var resultId = await AsTechnician(Recorder).RecordResult(ProcessId, "5.4", "mmol/L", "3.9-5.6", "Normal");

        Assert.Equal(process.Result!.Id, resultId);
        Assert.True(resultId > 0);
        Assert.Equal(ProcessStatus.Completed, process.Status);
        Assert.Equal(Now, process.CompletionDate);
        Assert.Equal(ResultStatus.Entered, process.Result.Status);
        Assert.True(process.IsOpen);
        Assert.Equal(["Begin", "SaveChanges", $"Audit ResultRecorded {resultId}", "SaveChanges", "Commit"], _journal.Entries);
        Assert.Equal(nameof(Result), _audit.Entries[0].EntityType);
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task RecordResult_on_a_process_that_is_not_processing_lets_the_DomainException_through()
    {
        _processes.Seed(AnalysisProcess.Assign(SampleId, RequestedAnalysisId, Recorder), ProcessId);

        await Assert.ThrowsAsync<DomainException>(() => AsTechnician(Recorder).RecordResult(ProcessId, "5.4", "", "", ""));

        AssertNothingSaved();
    }

    [Fact]
    public async Task RecordResult_by_another_technician_is_a_DomainException()
    {
        var process = SeedProcessing();

        await Assert.ThrowsAsync<DomainException>(() => AsTechnician(Validator).RecordResult(ProcessId, "5.4", "", "", ""));

        Assert.Null(process.Result);
        AssertNothingSaved();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RecordResult_without_a_value_is_a_DomainException(string value)
    {
        SeedProcessing();

        await Assert.ThrowsAsync<DomainException>(() => AsTechnician(Recorder).RecordResult(ProcessId, value, "", "", ""));

        AssertNothingSaved();
    }

    [Fact]
    public async Task RecordResult_of_a_cancelled_analysis_is_a_Conflict_before_the_domain_checks()
    {
        var process = SeedProcessing();
        _requestedAnalyses.Add(RequestedAnalysisId, PatientId, "Blood", RequestedAnalysisStatusInfo.Cancelled);

        // Another technician and an empty value would fail in the domain: the cancelled analysis comes first.
        await Assert.ThrowsAsync<ConflictException>(() => AsTechnician(Validator).RecordResult(ProcessId, "", "", "", ""));

        Assert.Null(process.Result);
        AssertNothingSaved();
    }

    [Fact]
    public async Task RecordResult_twice_is_a_DomainException()
    {
        var process = SeedProcessing();
        var service = AsTechnician(Recorder);
        await service.RecordResult(ProcessId, "5.4", "", "", "");
        var saves = _unitOfWork.Saves;

        await Assert.ThrowsAsync<DomainException>(() => service.RecordResult(ProcessId, "6.0", "", "", ""));

        Assert.Equal("5.4", process.Result!.Value);
        Assert.Equal(saves, _unitOfWork.Saves);
    }

    [Fact]
    public async Task RecordResult_of_a_missing_process_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsTechnician(Recorder).RecordResult(999, "5.4", "", "", ""));

        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(NotTechnicians))]
    public async Task RecordResult_is_forbidden_for_anyone_but_a_technician(string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).RecordResult(999, "5.4", "", "", ""));

        Assert.Empty(_journal.Entries);
        AssertNothingSaved();
    }

    // ValidateResult / RejectResult

    public static TheoryData<string> Reviews => new("Validate", "Reject");

    private static Task Review(ResultService service, string review, int resultId) =>
        review == "Validate" ? service.ValidateResult(resultId) : service.RejectResult(resultId);

    [Fact]
    public async Task ValidateResult_validates_as_the_caller_then_publishes_ResultValidated()
    {
        var process = SeedCompleted();

        await AsTechnician(Validator).ValidateResult(ResultId);

        Assert.Equal(ResultStatus.Validated, process.Result!.Status);
        Assert.Equal(Validator, process.Result.ValidatedByEmployeeId);
        Assert.Equal(Now, process.Result.ValidatedAt);
        Assert.False(process.IsOpen);
        Assert.Equal([$"Audit ResultValidated {ResultId}", "SaveChanges", "Publish ResultValidated"], _journal.Entries);
        Assert.Equal(nameof(Result), _audit.Entries[0].EntityType);
        Assert.Equal(new ResultValidated(ResultId, ProcessId, RequestedAnalysisId, Now), Assert.Single(_events.Published));
        Assert.Empty(process.DomainEvents);
    }

    [Fact]
    public async Task RejectResult_rejects_as_the_caller_then_publishes_ResultRejected()
    {
        var process = SeedCompleted();

        await AsTechnician(Validator).RejectResult(ResultId);

        Assert.Equal(ResultStatus.Rejected, process.Result!.Status);
        Assert.Equal(Validator, process.Result.ValidatedByEmployeeId);
        Assert.False(process.IsOpen);
        Assert.Equal([$"Audit ResultRejected {ResultId}", "SaveChanges", "Publish ResultRejected"], _journal.Entries);
        Assert.Equal(new ResultRejected(ResultId, ProcessId, RequestedAnalysisId, Now), Assert.Single(_events.Published));
        Assert.Empty(process.DomainEvents);
    }

    public static TheoryData<string, string> ReviewsByNonTechnicians()
    {
        var data = new TheoryData<string, string>();
        foreach (var review in new[] { "Validate", "Reject" })
        foreach (var who in new[] { Roles.LabEmployee, Roles.Administrator, "Patient", "Anonymous" })
        {
            data.Add(review, who);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ReviewsByNonTechnicians))]
    public async Task Step1_wrong_role_is_Forbidden_even_when_the_result_is_missing(string review, string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Review(Service(User(who)), review, 999));

        Assert.Equal(0, _accounts.StateReads);
        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task Step2_inactive_account_is_Forbidden_even_when_the_result_is_missing(string review)
    {
        _accounts.Get(Validator).IsActive = false;

        await Assert.ThrowsAsync<ForbiddenException>(() => Review(AsTechnician(Validator), review, 999));

        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task Step2_technician_without_an_account_is_Forbidden(string review)
    {
        SeedCompleted();

        await Assert.ThrowsAsync<ForbiddenException>(() => Review(AsTechnician(99), review, ResultId));

        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task Step3_missing_result_is_NotFound(string review)
    {
        SeedCompleted();

        await Assert.ThrowsAsync<NotFoundException>(() => Review(AsTechnician(Validator), review, 999));

        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task Step4_the_recorder_is_Forbidden_even_when_the_result_is_already_reviewed(string review)
    {
        var process = SeedCompleted();
        process.ValidateResult(Validator, Now.AddMinutes(-5));
        process.ClearEvents();

        // The result is no longer Entered (step 5 would fail too): the recorder check comes first.
        await Assert.ThrowsAsync<ForbiddenException>(() => Review(AsTechnician(Recorder), review, ResultId));

        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task Step5_a_validated_result_is_not_reviewed_again(string review)
    {
        var process = SeedCompleted();
        process.ValidateResult(Validator, Now.AddMinutes(-5));
        process.ClearEvents();
        _accounts.Add(22, "third@labflow.test", "pw", Roles.Technician);

        await Assert.ThrowsAsync<DomainException>(() => Review(AsTechnician(22), review, ResultId));

        Assert.Equal(ResultStatus.Validated, process.Result!.Status);
        Assert.Equal(Validator, process.Result.ValidatedByEmployeeId);
        AssertNothingSaved();
    }

    [Theory]
    [MemberData(nameof(Reviews))]
    public async Task A_review_publishes_nothing_when_saving_fails(string review)
    {
        SeedCompleted();
        _unitOfWork.FailWith = new ConcurrencyException("validated by someone else");

        await Assert.ThrowsAsync<ConcurrencyException>(() => Review(AsTechnician(Validator), review, ResultId));

        Assert.Equal("SaveChanges failed", _journal.Entries[^1]);
        Assert.Empty(_events.Published);
    }

    // GetPendingValidation

    [Fact]
    public async Task GetPendingValidation_returns_entered_results_of_others_with_their_values()
    {
        SeedCompleted(id: 70, resultId: 900, employeeId: Recorder, requestedAnalysisId: 11);
        SeedCompleted(id: 71, resultId: 901, employeeId: Validator, requestedAnalysisId: 12);
        SeedProcessing(id: 72, employeeId: Recorder, requestedAnalysisId: 13);
        SeedCompleted(id: 73, resultId: 903, employeeId: Recorder, requestedAnalysisId: 14).RejectResult(Validator, Now);
        _requestedAnalyses.Add(12, PatientId, "Blood");
        _requestedAnalyses.Add(14, PatientId, "Blood");

        var items = await AsTechnician(Validator).GetPendingValidation(1, 10);

        Assert.Equal([new(900, 70, 11, "5.4", "mmol/L", "3.9-5.6", "Normal", "A11", "Analysis 11")], items);
        Assert.Empty(_audit.Entries);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task GetPendingValidation_leaves_out_cancelled_analyses_with_one_batch_call()
    {
        SeedCompleted(id: 70, resultId: 900, requestedAnalysisId: 11);
        SeedCompleted(id: 71, resultId: 901, requestedAnalysisId: 12);
        SeedCompleted(id: 72, resultId: 902, requestedAnalysisId: 13);
        _requestedAnalyses.Add(12, PatientId, "Blood", RequestedAnalysisStatusInfo.Cancelled);
        _requestedAnalyses.Add(13, PatientId, "Blood");

        var items = await AsTechnician(Validator).GetPendingValidation(1, 10);

        Assert.Equal([900, 902], items.Select(i => i.ResultId));
        var call = Assert.Single(_requestedAnalyses.BatchCalls);
        Assert.Equal([11, 12, 13], call.Order());
    }

    [Fact]
    public async Task GetPendingValidation_takes_the_analysis_type_names_from_one_batch_call_and_shows_unknown_as_a_question_mark()
    {
        SeedCompleted(id: 70, resultId: 900, requestedAnalysisId: 11);
        SeedCompleted(id: 71, resultId: 901, requestedAnalysisId: 12);
        SeedCompleted(id: 72, resultId: 902, requestedAnalysisId: 13); // unknown to the Patient Portal
        _requestedAnalyses.Add(12, PatientId, "Urine");

        var items = await AsTechnician(Validator).GetPendingValidation(1, 10);

        Assert.Equal(
            [(900, "A11", "Analysis 11"), (901, "A12", "Analysis 12"), (902, "?", "?")],
            items.Select(i => (i.ResultId, i.AnalysisTypeCode, i.AnalysisTypeName)));
        var call = Assert.Single(_requestedAnalyses.BatchCalls);
        Assert.Equal([11, 12, 13], call.Order());
    }

    [Fact]
    public async Task GetPendingValidation_pages_by_process_id()
    {
        for (var i = 0; i < 5; i++)
        {
            SeedCompleted(id: 70 + i, resultId: 900 + i, requestedAnalysisId: RequestedAnalysisId);
        }

        var service = AsTechnician(Validator);

        Assert.Equal([900, 901], (await service.GetPendingValidation(1, 2)).Select(i => i.ResultId));
        Assert.Equal([902, 903], (await service.GetPendingValidation(2, 2)).Select(i => i.ResultId));
        Assert.Equal([904], (await service.GetPendingValidation(3, 2)).Select(i => i.ResultId));
        Assert.Empty(await service.GetPendingValidation(4, 2));
        Assert.Equal(3, _requestedAnalyses.BatchCalls.Count); // the empty page makes no call
    }

    [Fact]
    public async Task GetPendingValidation_accepts_the_maximum_page_size()
    {
        Assert.Empty(await AsTechnician(Validator).GetPendingValidation(1, ResultService.MaxPageSize));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    [InlineData(1, ResultService.MaxPageSize + 1)]
    public async Task GetPendingValidation_with_invalid_paging_is_a_ValidationException(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsTechnician(Validator).GetPendingValidation(page, pageSize));

        Assert.Empty(_journal.Entries);
    }

    [Theory]
    [MemberData(nameof(NotTechnicians))]
    public async Task GetPendingValidation_is_forbidden_for_anyone_but_a_technician(string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).GetPendingValidation(1, 10));

        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task GetPendingValidation_is_forbidden_for_a_technician_with_an_inactive_account()
    {
        _accounts.Get(Validator).IsActive = false;

        await Assert.ThrowsAsync<ForbiddenException>(() => AsTechnician(Validator).GetPendingValidation(0, 0));

        Assert.Empty(_journal.Entries);
    }
}
