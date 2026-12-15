using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// A type of analysis in the laboratory catalog (DDD 1.3). <see cref="Code"/> is unique and does not change;
/// the other fields are changed with <see cref="Update"/>. There is no deactivation in the first version.
/// </summary>
public class AnalysisType : AggregateRoot
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 200;
    public const int RequiredSampleTypeMaxLength = 100;

    private AnalysisType() { }

    private AnalysisType(string code)
    {
        Code = code;
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string Description { get; private set; } = null!;

    public string RequiredSampleType { get; private set; } = null!;

    /// <summary>Planned duration in minutes; always greater than zero.</summary>
    public int PlannedDuration { get; private set; }

    public static AnalysisType Create(
        string code, string name, string description, string requiredSampleType, int plannedDuration)
    {
        var type = new AnalysisType(Required(code, "code", CodeMaxLength));
        type.Update(name, description, requiredSampleType, plannedDuration);
        return type;
    }

    public void Update(string name, string description, string requiredSampleType, int plannedDuration)
    {
        var validName = Required(name, "name", NameMaxLength);
        var validDescription = Required(description, "description", int.MaxValue);
        var validSampleType = Required(requiredSampleType, "required sample type", RequiredSampleTypeMaxLength);
        if (plannedDuration <= 0)
        {
            throw new DomainException("The planned duration must be greater than zero minutes.");
        }

        Name = validName;
        Description = validDescription;
        RequiredSampleType = validSampleType;
        PlannedDuration = plannedDuration;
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
}
