using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.Entities;

/// <summary>
/// A patient of the laboratory (DDD 1.3, 1.11). The phone is verified when <see cref="PhoneVerifiedAt"/> is set;
/// changing to another number makes it unverified again.
/// </summary>
public class Patient : AggregateRoot
{
    public const int PersonalNumberMaxLength = 20;
    public const int FirstNameMaxLength = 200;
    public const int LastNameMaxLength = 200;

    private Patient() { }

    private Patient(
        string personalNumber, string firstName, string lastName, DateOnly dateOfBirth,
        Gender gender, PhoneNumber phone, string address)
    {
        PersonalNumber = personalNumber;
        FirstName = firstName;
        LastName = lastName;
        DateOfBirth = dateOfBirth;
        Gender = gender;
        Phone = phone;
        Address = address;
    }

    public string PersonalNumber { get; private set; } = null!;

    public string FirstName { get; private set; } = null!;

    public string LastName { get; private set; } = null!;

    public DateOnly DateOfBirth { get; private set; }

    public Gender Gender { get; private set; }

    public PhoneNumber Phone { get; private set; } = null!;

    /// <summary>Empty while the phone is not verified.</summary>
    public DateTime? PhoneVerifiedAt { get; private set; }

    public string Address { get; private set; } = null!;

    public bool IsPhoneVerified => PhoneVerifiedAt != null;

    public static Patient Register(
        string personalNumber, string firstName, string lastName, DateOnly dateOfBirth,
        Gender gender, PhoneNumber phone, string address, DateOnly today)
    {
        if (dateOfBirth > today)
        {
            throw new DomainException("The date of birth cannot be in the future.");
        }

        return new Patient(
            Required(personalNumber, "personal number", PersonalNumberMaxLength),
            Required(firstName, "first name", FirstNameMaxLength),
            Required(lastName, "last name", LastNameMaxLength),
            dateOfBirth,
            KnownGender(gender),
            phone ?? throw new DomainException("The phone number is required."),
            address ?? "");
    }

    public void ChangePhone(PhoneNumber newPhone)
    {
        if (newPhone is null)
        {
            throw new DomainException("The phone number is required.");
        }

        if (newPhone == Phone)
        {
            return;
        }

        Phone = newPhone;
        PhoneVerifiedAt = null;
    }

    public void VerifyPhone(DateTime now)
    {
        PhoneVerifiedAt ??= now;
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

    private static Gender KnownGender(Gender gender) =>
        Enum.IsDefined(gender) ? gender : throw new DomainException($"Unknown gender: {(int)gender}.");
}
