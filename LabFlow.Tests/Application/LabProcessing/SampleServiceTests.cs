using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Application.LabProcessing;

public class SampleServiceTests
{
    private const int PatientId = 42;
    private const int CallerEmployeeId = 7;
    private const int ExistingSampleId = 5;
    private const string ExistingBarcode = "S-2026-000077";

    private static readonly DateTime Now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CollectedAt = Now.AddHours(-1);

    private readonly Journal _journal = new();
    private readonly FakePatientQuery _patients = new();
    private readonly FakeSampleRepository _samples;
    private readonly FakeAnalysisProcessRepository _processes;
    private readonly FakeRequestedAnalysisQuery _requestedAnalyses = new();
    private readonly FakeBarcodeGenerator _barcodes;
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly FakeEventPublisher _events;

    public SampleServiceTests()
    {
        _patients.Existing.Add(PatientId);
        _samples = new FakeSampleRepository(_journal);
        _barcodes = new FakeBarcodeGenerator(_journal);
        _processes = new FakeAnalysisProcessRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _samples, _processes);
        _audit = new FakeAuditLog(_journal);
        _events = new FakeEventPublisher(_journal);
    }

    private SampleService Service(ICurrentUser user) =>
        new(_samples, _processes, _barcodes, _patients, _requestedAnalyses, _events, _unitOfWork, new FixedClock(Now), user, _audit);

    private SampleService AsStaff(string role = Roles.LabEmployee) =>
        Service(FakeCurrentUser.Staff(CallerEmployeeId, role));

    private Sample SeedSample() =>
        _samples.Seed(Sample.Collect(PatientId, "Blood", CollectedAt, 3, ExistingBarcode, Now), ExistingSampleId);

    public static TheoryData<string> StaffRoles => new(Roles.LabEmployee, Roles.Technician);

    public static TheoryData<string> ReadRoles => new(Roles.LabEmployee, Roles.Technician, Roles.Administrator);

    public static TheoryData<string> NotAllowedToChange => new("Administrator", "Patient", "Anonymous", "UnknownRole");

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(CallerEmployeeId, who)
    };

    private void AssertNoSideEffects()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_events.Published);
    }

    // RegisterSample

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task RegisterSample_saves_the_sample_and_its_audit_row_in_one_transaction(string role)
    {
        var id = await AsStaff(role).RegisterSample(PatientId, " Blood ", CollectedAt);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(sample.Id, id);
        Assert.True(id > 0);
        Assert.Equal(PatientId, sample.PatientId);
        Assert.Equal("Blood", sample.SampleType);
        Assert.Equal(CollectedAt, sample.CollectionDate);
        Assert.Equal(SampleStatus.Collected, sample.Status);
        Assert.Equal(
            ["Barcode S-2026-000001", "Begin", "Add", "SaveChanges", $"Audit SampleRegistered {id}", "SaveChanges", "Commit"],
            _journal.Entries);
        Assert.Equal(("SampleRegistered", nameof(Sample), (int?)id), (_audit.Entries[0].Action, _audit.Entries[0].EntityType, _audit.Entries[0].EntityId));
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task RegisterSample_uses_the_callers_employee_id_and_the_generated_barcode()
    {
        await Service(FakeCurrentUser.Staff(31, Roles.Technician)).RegisterSample(PatientId, "Urine", CollectedAt);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(31, sample.CollectedByEmployeeId);
        Assert.Equal("S-2026-000001", sample.Barcode);
        Assert.Equal(1, _barcodes.Calls);
    }

    [Theory]
    [MemberData(nameof(NotAllowedToChange))]
    public async Task RegisterSample_is_forbidden_for_others_before_anything_else(string who)
    {
        // The patient does not exist either: the role is checked first.
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).RegisterSample(999, "Blood", CollectedAt));

        Assert.Empty(_journal.Entries);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_for_a_missing_patient_is_NotFound_and_takes_no_barcode()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().RegisterSample(999, "Blood", CollectedAt));

        Assert.Equal(0, _barcodes.Calls);
        Assert.Empty(_samples.Saved);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_lets_a_DomainException_through_and_saves_nothing()
    {
        await Assert.ThrowsAsync<DomainException>(() => AsStaff().RegisterSample(PatientId, "Blood", Now.AddMinutes(1)));
        await Assert.ThrowsAsync<DomainException>(() => AsStaff().RegisterSample(PatientId, "  ", CollectedAt));

        Assert.Empty(_samples.Saved);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task RegisterSample_takes_a_collection_date_without_time_zone_as_UTC()
    {
        var unspecified = DateTime.SpecifyKind(CollectedAt, DateTimeKind.Unspecified);

        await AsStaff().RegisterSample(PatientId, "Blood", unspecified);

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(DateTimeKind.Utc, sample.CollectionDate.Kind);
        Assert.Equal(CollectedAt, sample.CollectionDate);
    }

    [Fact]
    public async Task RegisterSample_converts_a_local_collection_date_to_UTC()
    {
        await AsStaff().RegisterSample(PatientId, "Blood", CollectedAt.ToLocalTime());

        var sample = Assert.Single(_samples.Saved);
        Assert.Equal(DateTimeKind.Utc, sample.CollectionDate.Kind);
        Assert.Equal(CollectedAt, sample.CollectionDate);
    }

    [Fact]
    public async Task RegisterSample_rolls_back_when_saving_fails()
    {
        _unitOfWork.FailWith = new ConflictException("duplicate barcode");

        await Assert.ThrowsAsync<ConflictException>(() => AsStaff().RegisterSample(PatientId, "Blood", CollectedAt));

        Assert.Equal("Rollback", _journal.Entries[^1]);
        Assert.Empty(_audit.Entries);
    }

    // ReceiveSample

    [Theory]
    [MemberData(nameof(StaffRoles))]
    public async Task ReceiveSample_saves_then_publishes_SampleReceived_and_clears_the_events(string role)
    {
        var sample = SeedSample();

        await AsStaff(role).ReceiveSample(ExistingSampleId);

        Assert.Equal(SampleStatus.Received, sample.Status);
        Assert.Equal(
            [$"Audit SampleReceived {ExistingSampleId}", "SaveChanges", "Publish SampleReceived"],
            _journal.Entries);
        var e = Assert.IsType<SampleReceived>(Assert.Single(_events.Published));
        Assert.Equal(new SampleReceived(ExistingSampleId, PatientId, "Blood", CollectedAt, Now), e);
        Assert.Empty(sample.DomainEvents);
    }

    [Theory]
    [MemberData(nameof(NotAllowedToChange))]
    public async Task ReceiveSample_is_forbidden_for_others(string who)
    {
        var sample = SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).ReceiveSample(ExistingSampleId));

        Assert.Equal(SampleStatus.Collected, sample.Status);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().ReceiveSample(999));

        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_lets_a_DomainException_through_and_publishes_nothing()
    {
        var sample = SeedSample();
        sample.Receive(Now);
        sample.ClearEvents();

        await Assert.ThrowsAsync<DomainException>(() => AsStaff().ReceiveSample(ExistingSampleId));

        AssertNoSideEffects();
    }

    [Fact]
    public async Task ReceiveSample_publishes_nothing_when_saving_fails()
    {
        SeedSample();
        _unitOfWork.FailWith = new ConcurrencyException("changed by someone else");

        await Assert.ThrowsAsync<ConcurrencyException>(() => AsStaff().ReceiveSample(ExistingSampleId));

        Assert.Equal("SaveChanges failed", _journal.Entries[^1]);
        Assert.Empty(_events.Published);
    }

    // GetSample

    [Theory]
    [MemberData(nameof(ReadRoles))]
    public async Task GetSample_returns_the_detail_without_side_effects(string role)
    {
        SeedSample();

        var detail = await AsStaff(role).GetSample(ExistingSampleId);

        Assert.Equal(("Blood", PatientId, ExistingSampleId, ExistingBarcode, "Collected", CollectedAt),
            (detail.SampleType, detail.PatientId, detail.SampleId, detail.Barcode, detail.Status, detail.CollectionDate));
        Assert.Empty(_journal.Entries);
        AssertNoSideEffects();
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task GetSample_is_forbidden_for_non_staff(string who)
    {
        SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).GetSample(ExistingSampleId));
    }

    [Fact]
    public async Task GetSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff(Roles.Administrator).GetSample(999));
    }

    // FindByBarcode

    [Theory]
    [MemberData(nameof(ReadRoles))]
    public async Task FindByBarcode_returns_the_sample(string role)
    {
        SeedSample();

        var detail = await AsStaff(role).FindByBarcode(" " + ExistingBarcode + " ");

        Assert.Equal(ExistingSampleId, detail.SampleId);
        Assert.Equal(ExistingBarcode, detail.Barcode);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task FindByBarcode_of_an_unknown_barcode_is_NotFound()
    {
        SeedSample();

        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().FindByBarcode("S-2026-999999"));
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task FindByBarcode_is_forbidden_for_non_staff(string who)
    {
        SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).FindByBarcode(ExistingBarcode));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task FindByBarcode_without_a_barcode_is_a_ValidationException(string barcode)
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsStaff().FindByBarcode(barcode));
    }

    // CompleteSample

    private Sample SeedSampleIn(SampleStatus status)
    {
        var sample = SeedSample();
        if (status == SampleStatus.Cancelled)
        {
            sample.Cancel();
        }
        else
        {
            if (status >= SampleStatus.Received) sample.Receive(Now);
            if (status >= SampleStatus.Processing) sample.MarkProcessing();
            if (status >= SampleStatus.Completed) sample.Complete(hasOpenProcesses: false);
        }

        sample.ClearEvents();
        return sample;
    }

    /// <summary>A process of the existing sample for the requested analysis, known to the Patient Portal with that status.</summary>
    private AnalysisProcess SeedProcess(ProcessStage stage, int processId, int requestedAnalysisId,
        RequestedAnalysisStatusInfo? analysisStatus = RequestedAnalysisStatusInfo.InProgress)
    {
        if (analysisStatus is { } status)
        {
            _requestedAnalyses.Add(requestedAnalysisId, PatientId, "Blood", status);
        }

        return _processes.Seed(TestProcesses.At(stage, requestedAnalysisId, ExistingSampleId), processId, processId * 10);
    }

    [Fact]
    public async Task CompleteSample_completes_a_processing_sample_whose_processes_are_closed_and_audits()
    {
        var sample = SeedSampleIn(SampleStatus.Processing);
        SeedProcess(ProcessStage.ResultValidated, 70, 11);
        SeedProcess(ProcessStage.ResultRejected, 71, 12);
        SeedProcess(ProcessStage.Cancelled, 72, 13);

        await AsStaff().CompleteSample(ExistingSampleId);

        Assert.Equal(SampleStatus.Completed, sample.Status);
        Assert.Equal([$"Audit SampleCompleted {ExistingSampleId}", "SaveChanges"], _journal.Entries);
        Assert.Empty(_requestedAnalyses.BatchCalls); // no open process: nothing to ask the Patient Portal
        Assert.Empty(_events.Published);
    }

    [Theory]
    [InlineData(ProcessStage.Assigned)]
    [InlineData(ProcessStage.Processing)]
    [InlineData(ProcessStage.ResultEntered)]
    public async Task CompleteSample_is_blocked_by_an_open_process_and_saves_nothing(ProcessStage stage)
    {
        var sample = SeedSampleIn(SampleStatus.Processing);
        SeedProcess(ProcessStage.ResultValidated, 70, 11);
        SeedProcess(stage, 71, 12);
        SeedProcess(stage, 72, 13);

        var ex = await Assert.ThrowsAsync<DomainException>(() => AsStaff().CompleteSample(ExistingSampleId));

        Assert.Contains("71, 72", ex.Message);
        Assert.DoesNotContain("70", ex.Message);
        Assert.Equal(SampleStatus.Processing, sample.Status);
        AssertNoSideEffects();
    }

    [Theory]
    [InlineData(ProcessStage.Assigned)]
    [InlineData(ProcessStage.Processing)]
    public async Task CompleteSample_cancels_a_running_process_of_an_analysis_cancelled_in_the_Patient_Portal(ProcessStage stage)
    {
        var sample = SeedSampleIn(SampleStatus.Processing);
        var process = SeedProcess(stage, 70, 11, RequestedAnalysisStatusInfo.Cancelled);

        await AsStaff().CompleteSample(ExistingSampleId);

        Assert.Equal(ProcessStatus.Cancelled, process.Status);
        Assert.False(process.IsOpen);
        Assert.Equal(SampleStatus.Completed, sample.Status);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task An_entered_result_of_a_cancelled_analysis_does_not_block_and_is_not_cancelled()
    {
        var sample = SeedSampleIn(SampleStatus.Processing);
        var process = SeedProcess(ProcessStage.ResultEntered, 70, 11, RequestedAnalysisStatusInfo.Cancelled);

        await AsStaff().CompleteSample(ExistingSampleId);

        Assert.Equal(ProcessStatus.Completed, process.Status);
        Assert.Equal(ResultStatus.Entered, process.Result!.Status);
        Assert.True(process.IsOpen);
        Assert.Equal(SampleStatus.Completed, sample.Status);
    }

    [Fact]
    public async Task An_analysis_unknown_to_the_Patient_Portal_blocks()
    {
        SeedSampleIn(SampleStatus.Processing);
        SeedProcess(ProcessStage.Assigned, 70, 11, analysisStatus: null);

        var ex = await Assert.ThrowsAsync<DomainException>(() => AsStaff().CompleteSample(ExistingSampleId));

        Assert.Contains("70", ex.Message);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task When_blocked_the_clean_up_is_not_saved()
    {
        SeedSampleIn(SampleStatus.Processing);
        SeedProcess(ProcessStage.Assigned, 70, 11, RequestedAnalysisStatusInfo.Cancelled);
        SeedProcess(ProcessStage.Processing, 71, 12);

        await Assert.ThrowsAsync<DomainException>(() => AsStaff().CompleteSample(ExistingSampleId));

        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CompleteSample_asks_the_Patient_Portal_once_for_all_open_processes()
    {
        SeedSampleIn(SampleStatus.Processing);
        SeedProcess(ProcessStage.Assigned, 70, 11, RequestedAnalysisStatusInfo.Cancelled);
        SeedProcess(ProcessStage.ResultEntered, 71, 12, RequestedAnalysisStatusInfo.Cancelled);
        SeedProcess(ProcessStage.Processing, 72, 13, RequestedAnalysisStatusInfo.Cancelled);
        SeedProcess(ProcessStage.ResultValidated, 73, 14);

        await AsStaff().CompleteSample(ExistingSampleId);

        var call = Assert.Single(_requestedAnalyses.BatchCalls);
        Assert.Equal([11, 12, 13], call.Order());
    }

    [Theory]
    [InlineData(SampleStatus.Collected)]
    [InlineData(SampleStatus.Received)]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public async Task CompleteSample_of_a_sample_not_processing_is_a_DomainException(SampleStatus status)
    {
        var sample = SeedSampleIn(status);

        await Assert.ThrowsAsync<DomainException>(() => AsStaff().CompleteSample(ExistingSampleId));

        Assert.Equal(status, sample.Status);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task CompleteSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().CompleteSample(999));

        AssertNoSideEffects();
    }

    public static TheoryData<string> NotLabEmployees => new(Roles.Technician, Roles.Administrator, "Patient", "Anonymous");

    [Theory]
    [MemberData(nameof(NotLabEmployees))]
    public async Task CompleteSample_is_forbidden_for_anyone_but_a_lab_employee(string who)
    {
        var sample = SeedSampleIn(SampleStatus.Processing);

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).CompleteSample(ExistingSampleId));

        Assert.Equal(SampleStatus.Processing, sample.Status);
        AssertNoSideEffects();
    }

    // CancelSample

    [Theory]
    [InlineData(SampleStatus.Collected)]
    [InlineData(SampleStatus.Received)]
    [InlineData(SampleStatus.Processing)]
    public async Task CancelSample_cancels_the_sample_and_its_running_processes_in_one_save(SampleStatus status)
    {
        var sample = SeedSampleIn(status);
        var assigned = SeedProcess(ProcessStage.Assigned, 70, 11);
        var processing = SeedProcess(ProcessStage.Processing, 71, 12);
        var entered = SeedProcess(ProcessStage.ResultEntered, 72, 13);
        var validated = SeedProcess(ProcessStage.ResultValidated, 73, 14);

        await AsStaff().CancelSample(ExistingSampleId);

        Assert.Equal(SampleStatus.Cancelled, sample.Status);
        Assert.Equal(ProcessStatus.Cancelled, assigned.Status);
        Assert.Equal(ProcessStatus.Cancelled, processing.Status);
        Assert.Equal((ProcessStatus.Completed, ResultStatus.Entered, true), (entered.Status, entered.Result!.Status, entered.IsOpen));
        Assert.Equal(ResultStatus.Validated, validated.Result!.Status);
        Assert.Equal([$"Audit SampleCancelled {ExistingSampleId}", "SaveChanges"], _journal.Entries);
    }

    [Theory]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public async Task CancelSample_of_a_completed_or_cancelled_sample_is_a_DomainException(SampleStatus status)
    {
        var sample = SeedSampleIn(status);

        await Assert.ThrowsAsync<DomainException>(() => AsStaff().CancelSample(ExistingSampleId));

        Assert.Equal(status, sample.Status);
        AssertNoSideEffects();
    }

    [Fact]
    public async Task CancelSample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsStaff().CancelSample(999));

        AssertNoSideEffects();
    }

    [Theory]
    [MemberData(nameof(NotLabEmployees))]
    public async Task CancelSample_is_forbidden_for_anyone_but_a_lab_employee(string who)
    {
        var sample = SeedSampleIn(SampleStatus.Received);
        var process = SeedProcess(ProcessStage.Assigned, 70, 11);

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).CancelSample(ExistingSampleId));

        Assert.Equal(SampleStatus.Received, sample.Status);
        Assert.Equal(ProcessStatus.Assigned, process.Status);
        AssertNoSideEffects();
    }
}
