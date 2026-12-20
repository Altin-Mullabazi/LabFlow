using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Entities;

/// <summary>
/// The processing of one requested analysis on a sample by one employee (DDD 2.3, 2.11).
/// Lifecycle: Assigned → Processing → Completed (with an Entered <see cref="Result"/>), or Cancelled before that.
/// The process stays open until its result is validated or rejected by another employee, or it is cancelled.
/// <see cref="RequestedAnalysisId"/> is a plain domain reference to the Patient Portal module (only an int id); the
/// database foreign key is declared in Infrastructure.Shared.CrossModuleForeignKeys.
/// </summary>
public class AnalysisProcess : AggregateRoot
{
    private AnalysisProcess() { }

    private AnalysisProcess(int sampleId, int requestedAnalysisId, int employeeId)
    {
        SampleId = sampleId;
        RequestedAnalysisId = requestedAnalysisId;
        EmployeeId = employeeId;
        Status = ProcessStatus.Assigned;
        IsOpen = true;
    }

    public int SampleId { get; private set; }

    public int RequestedAnalysisId { get; private set; }

    /// <summary>The employee assigned to the process; only this employee starts it and records its result.</summary>
    public int EmployeeId { get; private set; }

    public DateTime? StartDate { get; private set; }

    public DateTime? CompletionDate { get; private set; }

    public ProcessStatus Status { get; private set; }

    public Result? Result { get; private set; }

    /// <summary>True until the result is validated or rejected, or the process is cancelled. Stored.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Assigned or Processing. Computed, not stored.</summary>
    public bool IsRunning => Status is ProcessStatus.Assigned or ProcessStatus.Processing;

    public static AnalysisProcess Assign(int sampleId, int requestedAnalysisId, int employeeId)
    {
        RequirePositive(sampleId, "sample id");
        RequirePositive(requestedAnalysisId, "requested analysis id");
        RequirePositive(employeeId, "employee id");

        return new AnalysisProcess(sampleId, requestedAnalysisId, employeeId);
    }

    public void Start(int callerEmployeeId, DateTime now)
    {
        EnsureStatus("started", ProcessStatus.Assigned);
        EnsureAssignedEmployee(callerEmployeeId, "start");

        Status = ProcessStatus.Processing;
        StartDate = now;
        AddEvent(new AnalysisStarted(Id, RequestedAnalysisId, now));
    }

    public void RecordResult(
        int callerEmployeeId, string value, string? unit, string? normalRange, string? interpretation, DateTime now)
    {
        EnsureStatus("given a result", ProcessStatus.Processing);
        EnsureAssignedEmployee(callerEmployeeId, "record the result of");

        if (Result is not null)
        {
            throw new DomainException("The result of this analysis process has already been recorded.");
        }

        Result = new Result(
            Required(value, "result value", Result.ValueMaxLength),
            Optional(unit, "unit", Result.UnitMaxLength),
            Optional(normalRange, "normal range", Result.NormalRangeMaxLength),
            Optional(interpretation, "interpretation", Result.InterpretationMaxLength));
        Status = ProcessStatus.Completed;
        CompletionDate = now;
    }

    public void ValidateResult(int validatorEmployeeId, DateTime now)
    {
        var result = EnsureReviewable(validatorEmployeeId, "validate");

        result.Validate(validatorEmployeeId, now);
        IsOpen = false;
        AddEvent(new ResultValidated(result.Id, Id, RequestedAnalysisId, now));
    }

    public void RejectResult(int validatorEmployeeId, DateTime now)
    {
        var result = EnsureReviewable(validatorEmployeeId, "reject");

        result.Reject(validatorEmployeeId, now);
        IsOpen = false;
        AddEvent(new ResultRejected(result.Id, Id, RequestedAnalysisId, now));
    }

    public void Cancel()
    {
        EnsureStatus("cancelled", ProcessStatus.Assigned, ProcessStatus.Processing);

        Status = ProcessStatus.Cancelled;
        IsOpen = false;
    }

    private Result EnsureReviewable(int validatorEmployeeId, string action)
    {
        RequirePositive(validatorEmployeeId, "validator employee id");

        if (Result is null)
        {
            throw new DomainException($"There is no result to {action}; this analysis process is {Status}.");
        }

        if (Result.Status != ResultStatus.Entered)
        {
            throw new DomainException($"Only an entered result can be reviewed; this result is already {Result.Status}.");
        }

        if (validatorEmployeeId == EmployeeId)
        {
            throw new DomainException($"The employee who entered the result cannot {action} it.");
        }

        return Result;
    }

    private void EnsureStatus(string action, params ProcessStatus[] allowed)
    {
        if (!allowed.Contains(Status))
        {
            throw new DomainException(
                $"An analysis process can be {action} only when it is {string.Join(" or ", allowed)}; this process is {Status}.");
        }
    }

    private void EnsureAssignedEmployee(int callerEmployeeId, string action)
    {
        if (callerEmployeeId != EmployeeId)
        {
            throw new DomainException($"Only the assigned employee can {action} this analysis process.");
        }
    }

    private static void RequirePositive(int id, string name)
    {
        if (id <= 0)
        {
            throw new DomainException($"The {name} must be positive.");
        }
    }

    private static string Required(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"The {name} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException($"The {name} must have at most {maxLength} characters.");
        }

        return trimmed;
    }

    private static string? Optional(string? value, string name, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Required(value, name, maxLength);
}
