using System.Net.Mail;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.LabProcessing.Entities;

/// <summary>
/// An employee of the laboratory. <see cref="Role"/> is the only source of the role used for authorization;
/// the login account (credentials, active flag, permissions) is kept apart, in Infrastructure.
/// </summary>
public class Employee : AggregateRoot
{
    public const int PersonalNumberMaxLength = 20;
    public const int FullNameMaxLength = 200;
    public const int EmailMaxLength = 256;
    public const int SpecializationMaxLength = 100;

    private Employee() { }

    private Employee(string personalNumber, string fullName, string email, EmployeeRole role, string? specialization)
    {
        PersonalNumber = personalNumber;
        FullName = fullName;
        Email = email;
        Role = role;
        Specialization = specialization;
    }

    public string PersonalNumber { get; private set; } = null!;

    public string FullName { get; private set; } = null!;

    /// <summary>Stored trimmed and in lower case, so uniqueness does not depend on letter case.</summary>
    public string Email { get; private set; } = null!;

    public EmployeeRole Role { get; private set; }

    public string? Specialization { get; private set; }

    public static Employee Create(string personalNumber, string fullName, string email, EmployeeRole role, string? specialization = null)
    {
        return new Employee(
            Required(personalNumber, "personal number", PersonalNumberMaxLength),
            Required(fullName, "full name", FullNameMaxLength),
            ValidEmail(email),
            KnownRole(role),
            Optional(specialization, "specialization", SpecializationMaxLength));
    }

    public void UpdateProfile(string fullName, string email, string? specialization)
    {
        var validFullName = Required(fullName, "full name", FullNameMaxLength);
        var validEmail = ValidEmail(email);
        var validSpecialization = Optional(specialization, "specialization", SpecializationMaxLength);

        FullName = validFullName;
        Email = validEmail;
        Specialization = validSpecialization;
    }

    public void ChangeRole(EmployeeRole role)
    {
        Role = KnownRole(role);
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

    private static string ValidEmail(string? email)
    {
        var trimmed = Required(email, "email", EmailMaxLength);

        // MailAddress also accepts "Name <a@b.c>"; only a bare address is valid here.
        if (!MailAddress.TryCreate(trimmed, out var address)
            || address.Address != trimmed
            || !address.Host.Contains('.'))
        {
            throw new DomainException($"'{trimmed}' is not a valid email address.");
        }

        return trimmed.ToLowerInvariant();
    }

    private static EmployeeRole KnownRole(EmployeeRole role) =>
        Enum.IsDefined(role) ? role : throw new DomainException($"Unknown role: {(int)role}.");
}
