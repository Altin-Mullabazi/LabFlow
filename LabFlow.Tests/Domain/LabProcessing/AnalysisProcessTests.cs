using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.LabProcessing;

public class AnalysisProcessTests
{
    private const int SampleId = 3;
    private const int RequestedAnalysisId = 11;
    private const int Technician = 7;
    private const int Validator = 8;

    private static readonly DateTime StartedAt = new(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime RecordedAt = StartedAt.AddHours(1);
    private static readonly DateTime ReviewedAt = StartedAt.AddHours(2);

    /// <summary>The states a process can reach; Validated and Rejected are Completed with a reviewed result.</summary>
    public enum Stage
    {
        Assigned,
        Processing,
        Completed,
        Validated,
        Rejected,
        Cancelled
    }

    private static AnalysisProcess At(Stage stage)
    {
        var p = AnalysisProcess.Assign(SampleId, RequestedAnalysisId, Technician);
        if (stage == Stage.Cancelled)
        {
            p.Cancel();
        }

        if (stage >= Stage.Processing && stage != Stage.Cancelled)
        {
            p.Start(Technician, StartedAt);
        }

        if (stage >= Stage.Completed && stage != Stage.Cancelled)
        {
            p.RecordResult(Technician, "5.4", "mmol/L", "3.9-5.6", "Normal", RecordedAt);
        }

        if (stage == Stage.Validated)
        {
            p.ValidateResult(Validator, ReviewedAt);
        }

        if (stage == Stage.Rejected)
        {
            p.RejectResult(Validator, ReviewedAt);
        }

        p.ClearEvents();
        return p;
    }

    public static TheoryData<Stage> AllStages => new(Enum.GetValues<Stage>());

    // Assign

    [Fact]
    public void Assign_creates_an_open_assigned_process_without_dates_or_result()
    {
        var p = AnalysisProcess.Assign(SampleId, RequestedAnalysisId, Technician);

        Assert.Equal(SampleId, p.SampleId);
        Assert.Equal(RequestedAnalysisId, p.RequestedAnalysisId);
        Assert.Equal(Technician, p.EmployeeId);
        Assert.Equal(ProcessStatus.Assigned, p.Status);
        Assert.True(p.IsOpen);
        Assert.True(p.IsRunning);
        Assert.Null(p.StartDate);
        Assert.Null(p.CompletionDate);
        Assert.Null(p.Result);
        Assert.Empty(p.DomainEvents);
        Assert.Equal(0, p.Version);
    }

    [Theory]
    [InlineData(0, 11, 7)]
    [InlineData(-1, 11, 7)]
    [InlineData(3, 0, 7)]
    [InlineData(3, -5, 7)]
    [InlineData(3, 11, 0)]
    [InlineData(3, 11, -2)]
    public void Assign_rejects_ids_that_are_not_positive(int sampleId, int requestedAnalysisId, int employeeId)
    {
        Assert.Throws<DomainException>(() => AnalysisProcess.Assign(sampleId, requestedAnalysisId, employeeId));
    }

    // Start

    [Fact]
    public void Start_by_the_assigned_employee_moves_to_processing_and_adds_AnalysisStarted()
    {
        var p = At(Stage.Assigned);

        p.Start(Technician, StartedAt);

        Assert.Equal(ProcessStatus.Processing, p.Status);
        Assert.Equal(StartedAt, p.StartDate);
        Assert.True(p.IsOpen);
        Assert.True(p.IsRunning);
        Assert.Equal(new AnalysisStarted(p.Id, RequestedAnalysisId, StartedAt), Assert.Single(p.DomainEvents));
    }

    [Fact]
    public void Start_by_another_employee_is_refused()
    {
        var p = At(Stage.Assigned);

        var ex = Assert.Throws<DomainException>(() => p.Start(Validator, StartedAt));

        Assert.Contains("assigned employee", ex.Message);
        Assert.Equal(ProcessStatus.Assigned, p.Status);
        Assert.Null(p.StartDate);
        Assert.Empty(p.DomainEvents);
    }

    [Theory]
    [InlineData(Stage.Processing)]
    [InlineData(Stage.Completed)]
    [InlineData(Stage.Validated)]
    [InlineData(Stage.Rejected)]
    [InlineData(Stage.Cancelled)]
    public void Start_is_refused_unless_assigned(Stage stage)
    {
        var p = At(stage);
        var status = p.Status;

        Assert.Throws<DomainException>(() => p.Start(Technician, StartedAt));
        Assert.Equal(status, p.Status);
        Assert.Empty(p.DomainEvents);
    }

    // RecordResult

    [Fact]
    public void RecordResult_creates_an_entered_result_completes_the_process_and_keeps_it_open()
    {
        var p = At(Stage.Processing);

        p.RecordResult(Technician, " 5.4 ", " mmol/L ", "3.9-5.6", "  ", RecordedAt);

        Assert.Equal(ProcessStatus.Completed, p.Status);
        Assert.Equal(RecordedAt, p.CompletionDate);
        Assert.True(p.IsOpen);
        Assert.False(p.IsRunning);
        Assert.NotNull(p.Result);
        Assert.Equal("5.4", p.Result.Value);
        Assert.Equal("mmol/L", p.Result.Unit);
        Assert.Equal("3.9-5.6", p.Result.NormalRange);
        Assert.Null(p.Result.Interpretation);
        Assert.Equal(ResultStatus.Entered, p.Result.Status);
        Assert.Null(p.Result.ValidatedAt);
        Assert.Null(p.Result.ValidatedByEmployeeId);
        Assert.Empty(p.DomainEvents);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void RecordResult_without_a_value_is_refused(string? value)
    {
        var p = At(Stage.Processing);

        Assert.Throws<DomainException>(() => p.RecordResult(Technician, value!, null, null, null, RecordedAt));
        Assert.Null(p.Result);
        Assert.Equal(ProcessStatus.Processing, p.Status);
    }

    [Fact]
    public void RecordResult_rejects_values_longer_than_their_columns()
    {
        var p = At(Stage.Processing);

        Assert.Throws<DomainException>(() =>
            p.RecordResult(Technician, new string('v', Result.ValueMaxLength + 1), null, null, null, RecordedAt));
        Assert.Throws<DomainException>(() =>
            p.RecordResult(Technician, "1", new string('u', Result.UnitMaxLength + 1), null, null, RecordedAt));
        Assert.Throws<DomainException>(() =>
            p.RecordResult(Technician, "1", null, new string('n', Result.NormalRangeMaxLength + 1), null, RecordedAt));
        Assert.Throws<DomainException>(() =>
            p.RecordResult(Technician, "1", null, null, new string('i', Result.InterpretationMaxLength + 1), RecordedAt));
        Assert.Null(p.Result);
    }

    [Fact]
    public void RecordResult_twice_is_refused()
    {
        var p = At(Stage.Processing);
        p.RecordResult(Technician, "5.4", null, null, null, RecordedAt);

        Assert.Throws<DomainException>(() => p.RecordResult(Technician, "6.0", null, null, null, RecordedAt));
        Assert.Equal("5.4", p.Result!.Value);
    }

    [Fact]
    public void RecordResult_by_another_employee_is_refused()
    {
        var p = At(Stage.Processing);

        Assert.Throws<DomainException>(() => p.RecordResult(Validator, "5.4", null, null, null, RecordedAt));
        Assert.Null(p.Result);
        Assert.Equal(ProcessStatus.Processing, p.Status);
    }

    [Theory]
    [InlineData(Stage.Assigned)]
    [InlineData(Stage.Completed)]
    [InlineData(Stage.Validated)]
    [InlineData(Stage.Rejected)]
    [InlineData(Stage.Cancelled)]
    public void RecordResult_is_refused_unless_processing(Stage stage)
    {
        var p = At(stage);
        var status = p.Status;

        Assert.Throws<DomainException>(() => p.RecordResult(Technician, "1", null, null, null, RecordedAt));
        Assert.Equal(status, p.Status);
    }

    // ValidateResult / RejectResult

    [Fact]
    public void ValidateResult_by_another_employee_validates_closes_and_adds_ResultValidated()
    {
        var p = At(Stage.Completed);

        p.ValidateResult(Validator, ReviewedAt);

        Assert.Equal(ResultStatus.Validated, p.Result!.Status);
        Assert.Equal(ReviewedAt, p.Result.ValidatedAt);
        Assert.Equal(Validator, p.Result.ValidatedByEmployeeId);
        Assert.Equal(ProcessStatus.Completed, p.Status);
        Assert.False(p.IsOpen);
        Assert.Equal(new ResultValidated(p.Result.Id, p.Id, RequestedAnalysisId, ReviewedAt), Assert.Single(p.DomainEvents));
    }

    [Fact]
    public void RejectResult_by_another_employee_rejects_closes_and_adds_ResultRejected()
    {
        var p = At(Stage.Completed);

        p.RejectResult(Validator, ReviewedAt);

        Assert.Equal(ResultStatus.Rejected, p.Result!.Status);
        Assert.Equal(ReviewedAt, p.Result.ValidatedAt);
        Assert.Equal(Validator, p.Result.ValidatedByEmployeeId);
        Assert.Equal(ProcessStatus.Completed, p.Status);
        Assert.False(p.IsOpen);
        Assert.Equal(new ResultRejected(p.Result.Id, p.Id, RequestedAnalysisId, ReviewedAt), Assert.Single(p.DomainEvents));
    }

    [Fact]
    public void The_employee_who_entered_the_result_cannot_validate_or_reject_it()
    {
        var p = At(Stage.Completed);

        Assert.Throws<DomainException>(() => p.ValidateResult(Technician, ReviewedAt));
        Assert.Throws<DomainException>(() => p.RejectResult(Technician, ReviewedAt));
        Assert.Equal(ResultStatus.Entered, p.Result!.Status);
        Assert.True(p.IsOpen);
        Assert.Empty(p.DomainEvents);
    }

    [Theory]
    [InlineData(Stage.Assigned)]
    [InlineData(Stage.Processing)]
    [InlineData(Stage.Cancelled)]
    public void A_process_without_a_result_cannot_be_validated_or_rejected(Stage stage)
    {
        var p = At(stage);
        var open = p.IsOpen;

        Assert.Throws<DomainException>(() => p.ValidateResult(Validator, ReviewedAt));
        Assert.Throws<DomainException>(() => p.RejectResult(Validator, ReviewedAt));
        Assert.Equal(open, p.IsOpen);
        Assert.Empty(p.DomainEvents);
    }

    [Theory]
    [InlineData(Stage.Validated, ResultStatus.Validated)]
    [InlineData(Stage.Rejected, ResultStatus.Rejected)]
    public void A_reviewed_result_cannot_be_validated_or_rejected_again(Stage stage, ResultStatus expected)
    {
        var p = At(stage);
        const int other = 9;

        var ex = Assert.Throws<DomainException>(() => p.ValidateResult(other, ReviewedAt.AddHours(1)));
        Assert.Throws<DomainException>(() => p.RejectResult(other, ReviewedAt.AddHours(1)));

        Assert.Contains(expected.ToString(), ex.Message);
        Assert.Equal(expected, p.Result!.Status);
        Assert.Equal(ReviewedAt, p.Result.ValidatedAt);
        Assert.Equal(Validator, p.Result.ValidatedByEmployeeId);
        Assert.Empty(p.DomainEvents);
    }

    [Theory]
    [InlineData(Stage.Validated)]
    [InlineData(Stage.Rejected)]
    public void After_review_nothing_changes_any_more(Stage stage)
    {
        var p = At(stage);
        var result = p.Result!;
        var snapshot = (p.Status, p.IsOpen, p.CompletionDate, result.Status, result.Value, result.ValidatedAt);

        Assert.Throws<DomainException>(() => p.Start(Technician, ReviewedAt));
        Assert.Throws<DomainException>(() => p.RecordResult(Technician, "9.9", null, null, null, ReviewedAt));
        Assert.Throws<DomainException>(() => p.Cancel());
        Assert.Throws<DomainException>(() => p.ValidateResult(9, ReviewedAt));
        Assert.Throws<DomainException>(() => p.RejectResult(9, ReviewedAt));

        Assert.Equal(snapshot, (p.Status, p.IsOpen, p.CompletionDate, result.Status, result.Value, result.ValidatedAt));
        Assert.Same(result, p.Result);
        Assert.Empty(p.DomainEvents);
    }

    // Cancel

    [Theory]
    [MemberData(nameof(AllStages))]
    public void Cancel_is_allowed_only_while_assigned_or_processing(Stage stage)
    {
        var p = At(stage);
        var status = p.Status;
        var open = p.IsOpen;

        if (stage is Stage.Assigned or Stage.Processing)
        {
            p.Cancel();
            Assert.Equal(ProcessStatus.Cancelled, p.Status);
            Assert.False(p.IsOpen);
            Assert.False(p.IsRunning);
        }
        else
        {
            Assert.Throws<DomainException>(() => p.Cancel());
            Assert.Equal(status, p.Status);
            Assert.Equal(open, p.IsOpen);
        }
    }

    // IsOpen / IsRunning in every stage

    [Theory]
    [InlineData(Stage.Assigned, true, true)]
    [InlineData(Stage.Processing, true, true)]
    [InlineData(Stage.Completed, true, false)]
    [InlineData(Stage.Validated, false, false)]
    [InlineData(Stage.Rejected, false, false)]
    [InlineData(Stage.Cancelled, false, false)]
    public void IsOpen_and_IsRunning_in_every_stage(Stage stage, bool isOpen, bool isRunning)
    {
        var p = At(stage);

        Assert.Equal(isOpen, p.IsOpen);
        Assert.Equal(isRunning, p.IsRunning);
    }
}
