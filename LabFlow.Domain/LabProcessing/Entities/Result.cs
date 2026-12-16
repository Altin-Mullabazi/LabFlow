using LabFlow.Domain.LabProcessing.Enums;

namespace LabFlow.Domain.LabProcessing.Entities;

/// <summary>
/// The result of an <see cref="AnalysisProcess"/>. Part of that aggregate: it is created and changed only through
/// the root, so its constructor and state changes are internal; the root checks the rules.
/// Once Validated or Rejected it does not change any more.
/// </summary>
public sealed class Result
{
    public const int ValueMaxLength = 200;
    public const int UnitMaxLength = 50;
    public const int NormalRangeMaxLength = 100;
    public const int InterpretationMaxLength = 1000;

    private Result() { }

    internal Result(string value, string? unit, string? normalRange, string? interpretation)
    {
        Value = value;
        Unit = unit;
        NormalRange = normalRange;
        Interpretation = interpretation;
        Status = ResultStatus.Entered;
    }

    public int Id { get; private set; }

    public int AnalysisProcessId { get; private set; }

    public string Value { get; private set; } = null!;

    public string? Unit { get; private set; }

    public string? NormalRange { get; private set; }

    public string? Interpretation { get; private set; }

    public ResultStatus Status { get; private set; }

    /// <summary>When the result was validated or rejected.</summary>
    public DateTime? ValidatedAt { get; private set; }

    /// <summary>The employee who validated or rejected the result.</summary>
    public int? ValidatedByEmployeeId { get; private set; }

    internal void Validate(int validatorEmployeeId, DateTime now) => Review(ResultStatus.Validated, validatorEmployeeId, now);

    internal void Reject(int validatorEmployeeId, DateTime now) => Review(ResultStatus.Rejected, validatorEmployeeId, now);

    private void Review(ResultStatus status, int validatorEmployeeId, DateTime now)
    {
        Status = status;
        ValidatedAt = now;
        ValidatedByEmployeeId = validatorEmployeeId;
    }
}
