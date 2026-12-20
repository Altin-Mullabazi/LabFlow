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

public class AnalysisProcessServiceTests
{
    private const int PatientId = 42;
    private const int OtherPatientId = 43;
    private const int SampleId = 5;
    private const int RequestedAnalysisId = 11;
    private const int TechnicianId = 20;
    private const int OtherTechnicianId = 21;
    private const int LabEmployeeId = 30;
    private const int ProcessId = 70;

    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly Journal _journal = new();
    private readonly FakeSampleRepository _samples;
    private readonly FakeAnalysisProcessRepository _processes;
    private readonly FakeEmployeeRepository _employees = new();
    private readonly FakeStaffAccountGateway _accounts = new();
    private readonly FakeRequestedAnalysisQuery _requestedAnalyses = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly FakeEventPublisher _events;

    public AnalysisProcessServiceTests()
    {
        _samples = new FakeSampleRepository(_journal);
        _processes = new FakeAnalysisProcessRepository(_journal);
        _unitOfWork = new FakeUnitOfWork(_journal, _samples, _processes);
        _audit = new FakeAuditLog(_journal);
        _events = new FakeEventPublisher(_journal);

        _employees.Seed(TechnicianId, EmployeeRole.Technician);
        _employees.Seed(OtherTechnicianId, EmployeeRole.Technician);
        _employees.Seed(LabEmployeeId, EmployeeRole.LabEmployee);
        _accounts.Add(TechnicianId, "tech@labflow.test", "pw", Roles.Technician);
        _accounts.Add(OtherTechnicianId, "tech2@labflow.test", "pw", Roles.Technician);
        _accounts.Add(LabEmployeeId, "lab@labflow.test", "pw", Roles.LabEmployee);
        _requestedAnalyses.Add(RequestedAnalysisId, PatientId, "Blood");
    }

    private AnalysisProcessService Service(ICurrentUser user) =>
        new(_processes, _samples, _employees, _accounts, _requestedAnalyses, _events, _unitOfWork, new FixedClock(Now), user, _audit);

    private AnalysisProcessService As(string role, int employeeId = LabEmployeeId) =>
        Service(FakeCurrentUser.Staff(employeeId, role));

    private AnalysisProcessService AsTechnician(int employeeId = TechnicianId) => As(Roles.Technician, employeeId);

    private Sample SeedSample(SampleStatus status = SampleStatus.Received, string type = "Blood", int patientId = PatientId)
    {
        var sample = Sample.Collect(patientId, type, Now.AddHours(-2), LabEmployeeId, "S-2026-000005", Now.AddHours(-2));
        if (status == SampleStatus.Cancelled)
        {
            sample.Cancel();
        }
        else
        {
            if (status >= SampleStatus.Received) sample.Receive(Now.AddHours(-1));
            if (status >= SampleStatus.Processing) sample.MarkProcessing();
            if (status >= SampleStatus.Completed) sample.Complete(hasOpenProcesses: false);
        }

        sample.ClearEvents();
        return _samples.Seed(sample, SampleId);
    }

    private AnalysisProcess SeedProcess(int requestedAnalysisId = RequestedAnalysisId, int id = ProcessId)
    {
        var process = AnalysisProcess.Assign(SampleId, requestedAnalysisId, TechnicianId);
        return _processes.Seed(process, id);
    }

    private void AssertNothingSaved()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_events.Published);
    }

    private static ICurrentUser User(string who) => who switch
    {
        "Patient" => FakeCurrentUser.Patient(PatientId),
        "Anonymous" => FakeCurrentUser.Anonymous(),
        _ => FakeCurrentUser.Staff(TechnicianId, who)
    };

    // AssignAnalysis: success

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task AssignAnalysis_assigns_touches_the_sample_and_audits_in_one_transaction(string role)
    {
        var sample = SeedSample();

        var id = await As(role).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId);

        var process = Assert.Single(_processes.Saved);
        Assert.Equal(process.Id, id);
        Assert.Equal((SampleId, RequestedAnalysisId, TechnicianId, ProcessStatus.Assigned, true),
            (process.SampleId, process.RequestedAnalysisId, process.EmployeeId, process.Status, process.IsOpen));
        Assert.True(sample.TouchRequested);
        Assert.Equal(
            ["HasOpenForRequestedAnalysis", "Begin", "Add", "SaveChanges", $"Audit AnalysisAssigned {id}", "SaveChanges", "Commit"],
            _journal.Entries);
        Assert.Equal(nameof(AnalysisProcess), _audit.Entries[0].EntityType);
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task AssignAnalysis_is_allowed_on_a_sample_already_processing()
    {
        SeedSample(SampleStatus.Processing);

        await As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId);

        Assert.Single(_processes.Saved);
    }

    [Fact]
    public async Task AssignAnalysis_compares_the_sample_type_ignoring_case()
    {
        SeedSample(type: "BLOOD");

        await As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId);

        Assert.Single(_processes.Saved);
    }

    // AssignAnalysis: each check fails on its own, in order

    [Theory]
    [InlineData(Roles.Technician)]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task Step1_wrong_role_is_Forbidden_even_when_the_sample_is_missing(string who)
    {
        // No sample is seeded: the role is checked before anything else.
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId));

        Assert.Empty(_journal.Entries);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Step2_missing_sample_is_NotFound_even_when_everything_else_is_wrong_too()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, 999, 999));

        AssertNothingSaved();
    }

    [Theory]
    [InlineData(SampleStatus.Collected)]
    [InlineData(SampleStatus.Completed)]
    [InlineData(SampleStatus.Cancelled)]
    public async Task Step3_sample_not_received_or_processing_is_a_DomainException_before_the_analysis_is_read(SampleStatus status)
    {
        SeedSample(status);

        // The requested analysis does not exist either: the sample status comes first.
        await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, 999, TechnicianId));

        AssertNothingSaved();
    }

    [Fact]
    public async Task Step4_missing_requested_analysis_is_NotFound()
    {
        SeedSample();

        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, 999, 999));

        AssertNothingSaved();
    }

    [Theory]
    [InlineData(RequestedAnalysisStatusInfo.Completed)]
    [InlineData(RequestedAnalysisStatusInfo.Cancelled)]
    public async Task Step5_completed_or_cancelled_analysis_is_a_Conflict_before_type_and_patient(RequestedAnalysisStatusInfo status)
    {
        SeedSample();
        _requestedAnalyses.Add(RequestedAnalysisId, OtherPatientId, "Urine", status);

        await Assert.ThrowsAsync<ConflictException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, 999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task Step6_wrong_sample_type_is_a_DomainException_before_the_patient()
    {
        SeedSample();
        _requestedAnalyses.Add(RequestedAnalysisId, OtherPatientId, "Urine");

        var ex = await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, 999));

        Assert.Contains("Urine", ex.Message);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Step7_other_patient_is_a_DomainException_before_the_employee()
    {
        SeedSample();
        _requestedAnalyses.Add(RequestedAnalysisId, OtherPatientId, "Blood");

        var ex = await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, 999));

        Assert.Contains("patient", ex.Message);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Step8_missing_employee_is_NotFound()
    {
        SeedSample();

        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, 999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task Step8_employee_who_is_not_a_technician_is_a_DomainException()
    {
        SeedSample();

        await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, LabEmployeeId));

        AssertNothingSaved();
    }

    [Fact]
    public async Task Step8_technician_without_an_account_is_a_DomainException()
    {
        SeedSample();
        _employees.Seed(22, EmployeeRole.Technician);

        await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, 22));

        AssertNothingSaved();
    }

    [Fact]
    public async Task Step8_technician_with_an_inactive_account_is_a_DomainException_before_the_open_process_check()
    {
        SeedSample();
        SeedProcess();
        _accounts.Get(TechnicianId).IsActive = false;

        await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId));

        Assert.DoesNotContain("HasOpenForRequestedAnalysis", _journal.Entries);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Step9_an_open_process_for_the_analysis_is_a_Conflict()
    {
        var sample = SeedSample();
        SeedProcess();

        await Assert.ThrowsAsync<ConflictException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, OtherTechnicianId));

        Assert.False(sample.TouchRequested);
        Assert.Single(_processes.Saved);
        AssertNothingSaved();
    }

    [Fact]
    public async Task Step9_a_cancelled_process_does_not_block_a_new_assignment()
    {
        SeedSample();
        SeedProcess().Cancel();

        await As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, OtherTechnicianId);

        Assert.Equal(2, _processes.Saved.Count);
    }

    [Fact]
    public async Task AssignAnalysis_rolls_back_when_saving_fails()
    {
        SeedSample();
        _unitOfWork.FailWith = new ConflictException("duplicate open process");

        await Assert.ThrowsAsync<ConflictException>(() => As(Roles.LabEmployee).AssignAnalysis(SampleId, RequestedAnalysisId, TechnicianId));

        Assert.Equal("Rollback", _journal.Entries[^1]);
        Assert.Empty(_audit.Entries);
    }

    // StartProcess

    [Fact]
    public async Task StartProcess_starts_moves_the_sample_to_processing_then_publishes_AnalysisStarted()
    {
        var sample = SeedSample();
        var process = SeedProcess();

        await AsTechnician().StartProcess(ProcessId);

        Assert.Equal(ProcessStatus.Processing, process.Status);
        Assert.Equal(Now, process.StartDate);
        Assert.Equal(SampleStatus.Processing, sample.Status);
        Assert.Equal([$"Audit AnalysisStarted {ProcessId}", "SaveChanges", "Publish AnalysisStarted"], _journal.Entries);
        Assert.Equal(new AnalysisStarted(ProcessId, RequestedAnalysisId, Now), Assert.Single(_events.Published));
        Assert.Empty(process.DomainEvents);
    }

    [Fact]
    public async Task StartProcess_on_a_sample_already_processing_keeps_it_processing()
    {
        var sample = SeedSample(SampleStatus.Processing);
        SeedProcess();

        await AsTechnician().StartProcess(ProcessId);

        Assert.Equal(SampleStatus.Processing, sample.Status);
    }

    [Fact]
    public async Task StartProcess_by_another_technician_is_a_DomainException_and_publishes_nothing()
    {
        var sample = SeedSample();
        var process = SeedProcess();

        await Assert.ThrowsAsync<DomainException>(() => AsTechnician(OtherTechnicianId).StartProcess(ProcessId));

        Assert.Equal(ProcessStatus.Assigned, process.Status);
        Assert.Equal(SampleStatus.Received, sample.Status);
        AssertNothingSaved();
    }

    [Fact]
    public async Task StartProcess_of_a_cancelled_analysis_is_a_Conflict()
    {
        SeedSample();
        var process = SeedProcess();
        _requestedAnalyses.Add(RequestedAnalysisId, PatientId, "Blood", RequestedAnalysisStatusInfo.Cancelled);

        await Assert.ThrowsAsync<ConflictException>(() => AsTechnician().StartProcess(ProcessId));

        Assert.Equal(ProcessStatus.Assigned, process.Status);
        AssertNothingSaved();
    }

    [Fact]
    public async Task StartProcess_of_a_missing_process_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsTechnician().StartProcess(999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task StartProcess_publishes_nothing_when_saving_fails()
    {
        SeedSample();
        SeedProcess();
        _unitOfWork.FailWith = new ConcurrencyException("changed by someone else");

        await Assert.ThrowsAsync<ConcurrencyException>(() => AsTechnician().StartProcess(ProcessId));

        Assert.Equal("SaveChanges failed", _journal.Entries[^1]);
        Assert.Empty(_events.Published);
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task StartProcess_is_forbidden_for_anyone_but_a_technician(string who)
    {
        SeedSample();
        var process = SeedProcess();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).StartProcess(ProcessId));

        Assert.Equal(ProcessStatus.Assigned, process.Status);
        AssertNothingSaved();
    }

    // CancelProcess

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task CancelProcess_cancels_audits_and_saves(string role)
    {
        var process = SeedProcess();

        await As(role).CancelProcess(ProcessId);

        Assert.Equal(ProcessStatus.Cancelled, process.Status);
        Assert.False(process.IsOpen);
        Assert.Equal([$"Audit ProcessCancelled {ProcessId}", "SaveChanges"], _journal.Entries);
        Assert.Empty(_events.Published);
    }

    [Fact]
    public async Task CancelProcess_of_a_missing_process_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.LabEmployee).CancelProcess(999));

        AssertNothingSaved();
    }

    [Fact]
    public async Task CancelProcess_of_a_completed_process_lets_the_DomainException_through()
    {
        var process = SeedProcess();
        process.Start(TechnicianId, Now);
        process.RecordResult(TechnicianId, "5.4", null, null, null, Now);

        await Assert.ThrowsAsync<DomainException>(() => As(Roles.LabEmployee).CancelProcess(ProcessId));

        AssertNothingSaved();
    }

    [Theory]
    [InlineData(Roles.Technician)]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    public async Task CancelProcess_is_forbidden_for_others(string who)
    {
        var process = SeedProcess();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).CancelProcess(ProcessId));

        Assert.Equal(ProcessStatus.Assigned, process.Status);
        AssertNothingSaved();
    }

    // ListProcessesBySample

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Technician)]
    [InlineData(Roles.Administrator)]
    public async Task ListProcessesBySample_lists_processes_with_and_without_result_without_side_effects(string role)
    {
        SeedSample();
        SeedProcess(RequestedAnalysisId, ProcessId);
        var withResult = AnalysisProcess.Assign(SampleId, 12, TechnicianId);
        withResult.Start(TechnicianId, Now);
        withResult.RecordResult(TechnicianId, "5.4", "mmol/L", null, null, Now);
        _processes.Seed(withResult, ProcessId + 1, resultId: 900);

        var list = await As(role).ListProcessesBySample(SampleId);

        Assert.Equal(
            [
                new(ProcessId, RequestedAnalysisId, TechnicianId, "Assigned", true, null, null,
                    FakeRequestedAnalysisQuery.Code(RequestedAnalysisId), FakeRequestedAnalysisQuery.Name(RequestedAnalysisId)),
                new(ProcessId + 1, 12, TechnicianId, "Completed", true, 900, "Entered", "?", "?") // 12 is unknown to the Patient Portal
            ],
            list);
        var call = Assert.Single(_requestedAnalyses.BatchCalls);
        Assert.Equal([RequestedAnalysisId, 12], call.Order());
        Assert.Empty(_journal.Entries);
        AssertNothingSaved();
    }

    [Fact]
    public async Task ListProcessesBySample_of_a_sample_without_processes_is_empty()
    {
        SeedSample();

        Assert.Empty(await As(Roles.Technician).ListProcessesBySample(SampleId));
        Assert.Empty(_requestedAnalyses.BatchCalls);
    }

    [Fact]
    public async Task ListProcessesBySample_of_a_missing_sample_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.LabEmployee).ListProcessesBySample(999));
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    [InlineData("UnknownRole")]
    public async Task ListProcessesBySample_is_forbidden_for_others(string who)
    {
        SeedSample();

        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).ListProcessesBySample(SampleId));
    }

    // GetWorklist

    /// <summary>A process of the employee for a new requested analysis with the given priority and status in M1.</summary>
    private AnalysisProcess SeedWork(int processId, int requestedAnalysisId, ProcessStage stage = ProcessStage.Assigned,
        AnalysisPriorityInfo priority = AnalysisPriorityInfo.Routine,
        RequestedAnalysisStatusInfo? analysisStatus = RequestedAnalysisStatusInfo.SampleReceived,
        int employeeId = TechnicianId)
    {
        if (analysisStatus is { } status)
        {
            _requestedAnalyses.Add(requestedAnalysisId, PatientId, "Blood", status, priority);
        }

        AnalysisProcess process;
        if (employeeId == TechnicianId)
        {
            process = TestProcesses.At(stage, requestedAnalysisId, SampleId);
        }
        else
        {
            process = AnalysisProcess.Assign(SampleId, requestedAnalysisId, employeeId);
        }

        return _processes.Seed(process, processId);
    }

    [Fact]
    public async Task GetWorklist_lists_the_running_work_urgent_first_then_by_process_id()
    {
        SeedWork(70, 101);
        SeedWork(71, 102, ProcessStage.Processing, AnalysisPriorityInfo.Urgent);
        SeedWork(72, 103);
        SeedWork(73, 104, priority: AnalysisPriorityInfo.Urgent);

        var list = await AsTechnician().GetWorklist(TechnicianId, 1, 10);

        Assert.Equal(
            [
                new(71, SampleId, 102, "Processing", "Urgent", "A102", "Analysis 102"),
                new(73, SampleId, 104, "Assigned", "Urgent", "A104", "Analysis 104"),
                new(70, SampleId, 101, "Assigned", "Routine", "A101", "Analysis 101"),
                new(72, SampleId, 103, "Assigned", "Routine", "A103", "Analysis 103")
            ],
            list);
        Assert.Equal(["ListRunningByEmployee"], _journal.Entries);
        AssertNothingSaved();
    }

    [Fact]
    public async Task GetWorklist_takes_the_analysis_type_names_from_the_one_batch_call()
    {
        SeedWork(70, 101);
        SeedWork(71, 102, ProcessStage.Processing);

        var list = await AsTechnician().GetWorklist(TechnicianId, 1, 10);

        Assert.Equal(
            [(70, "A101", "Analysis 101"), (71, "A102", "Analysis 102")],
            list.Select(i => (i.ProcessId, i.AnalysisTypeCode, i.AnalysisTypeName)));
        Assert.Single(_requestedAnalyses.BatchCalls);
    }

    [Fact]
    public async Task GetWorklist_includes_only_assigned_and_processing_processes()
    {
        SeedWork(70, 101, ProcessStage.Assigned);
        SeedWork(71, 102, ProcessStage.Processing);
        SeedWork(72, 103, ProcessStage.ResultEntered);
        SeedWork(73, 104, ProcessStage.ResultValidated);
        SeedWork(74, 105, ProcessStage.ResultRejected);
        SeedWork(75, 106, ProcessStage.Cancelled);
        SeedWork(76, 107, employeeId: OtherTechnicianId);

        var list = await AsTechnician().GetWorklist(TechnicianId, 1, 10);

        Assert.Equal([70, 71], list.Select(i => i.ProcessId));
    }

    [Fact]
    public async Task GetWorklist_leaves_out_analyses_cancelled_in_or_unknown_to_the_Patient_Portal_with_one_call()
    {
        SeedWork(70, 101);
        SeedWork(71, 102, analysisStatus: RequestedAnalysisStatusInfo.Cancelled);
        SeedWork(72, 103, analysisStatus: null);
        SeedWork(73, 104, analysisStatus: RequestedAnalysisStatusInfo.InProgress);

        var list = await AsTechnician().GetWorklist(TechnicianId, 1, 10);

        Assert.Equal([70, 73], list.Select(i => i.ProcessId));
        var call = Assert.Single(_requestedAnalyses.BatchCalls);
        Assert.Equal([101, 102, 103, 104], call.Order());
    }

    [Fact]
    public async Task GetWorklist_pages_after_sorting()
    {
        for (var i = 0; i < 5; i++)
        {
            SeedWork(70 + i, 101 + i, priority: i == 4 ? AnalysisPriorityInfo.Urgent : AnalysisPriorityInfo.Routine);
        }

        var service = AsTechnician();

        Assert.Equal([74, 70], (await service.GetWorklist(TechnicianId, 1, 2)).Select(i => i.ProcessId));
        Assert.Equal([71, 72], (await service.GetWorklist(TechnicianId, 2, 2)).Select(i => i.ProcessId));
        Assert.Equal([73], (await service.GetWorklist(TechnicianId, 3, 2)).Select(i => i.ProcessId));
        Assert.Empty(await service.GetWorklist(TechnicianId, 4, 2));
    }

    [Fact]
    public async Task GetWorklist_of_an_employee_without_running_work_is_empty_without_asking_the_Patient_Portal()
    {
        Assert.Empty(await AsTechnician().GetWorklist(TechnicianId, 1, 10));
        Assert.Empty(_requestedAnalyses.BatchCalls);
    }

    [Fact]
    public async Task A_technician_cannot_see_the_worklist_of_another_employee()
    {
        SeedWork(70, 101, employeeId: OtherTechnicianId);

        // Invalid paging too: the own-list check comes first.
        await Assert.ThrowsAsync<ForbiddenException>(() => AsTechnician().GetWorklist(OtherTechnicianId, 0, 0));

        Assert.Empty(_journal.Entries);
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task Lab_employees_and_administrators_see_the_worklist_of_any_employee(string role)
    {
        SeedWork(70, 101, employeeId: OtherTechnicianId);

        var list = await As(role).GetWorklist(OtherTechnicianId, 1, 10);

        Assert.Equal([70], list.Select(i => i.ProcessId));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, 0)]
    [InlineData(1, -3)]
    [InlineData(1, AnalysisProcessService.MaxPageSize + 1)]
    public async Task GetWorklist_with_invalid_paging_is_a_ValidationException_before_the_employee_is_read(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() => As(Roles.LabEmployee).GetWorklist(999, page, pageSize));

        Assert.Empty(_journal.Entries);
    }

    [Fact]
    public async Task GetWorklist_accepts_the_maximum_page_size()
    {
        Assert.Empty(await AsTechnician().GetWorklist(TechnicianId, 1, AnalysisProcessService.MaxPageSize));
    }

    [Fact]
    public async Task GetWorklist_of_a_missing_employee_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => As(Roles.Administrator).GetWorklist(999, 1, 10));

        Assert.Empty(_journal.Entries);
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Anonymous")]
    [InlineData("UnknownRole")]
    public async Task GetWorklist_is_forbidden_for_others(string who)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(User(who)).GetWorklist(TechnicianId, 1, 10));

        Assert.Empty(_journal.Entries);
    }
}
