using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;
using Xunit;

namespace LabFlow.Tests.Domain.PatientPortal;

public class PatientTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly PhoneNumber Phone = PhoneNumber.Parse("044 123 456", "+383");
    private static readonly PhoneNumber OtherPhone = PhoneNumber.Parse("049 987 654", "+383");

    private static Patient NewPatient() =>
        Patient.Register("1234567890", "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, Phone, "Prishtinë", Today);

    [Fact]
    public void Register_sets_the_fields_with_an_unverified_phone_and_version_zero()
    {
        var p = Patient.Register(" 1234567890 ", " Arta ", " Krasniqi ", new DateOnly(1990, 5, 1), Gender.Female, Phone, "Prishtinë", Today);

        Assert.Equal("1234567890", p.PersonalNumber);
        Assert.Equal("Arta", p.FirstName);
        Assert.Equal("Krasniqi", p.LastName);
        Assert.Equal(new DateOnly(1990, 5, 1), p.DateOfBirth);
        Assert.Equal(Gender.Female, p.Gender);
        Assert.Equal(Phone, p.Phone);
        Assert.Equal("Prishtinë", p.Address);
        Assert.Null(p.PhoneVerifiedAt);
        Assert.False(p.IsPhoneVerified);
        Assert.Equal(0, p.Version);
    }

    [Fact]
    public void A_patient_born_today_is_valid()
    {
        var p = Patient.Register("1", "Arta", "Krasniqi", Today, Gender.Other, Phone, "", Today);

        Assert.Equal(Today, p.DateOfBirth);
    }

    [Fact]
    public void A_null_address_is_stored_as_empty()
    {
        var p = Patient.Register("1", "Arta", "Krasniqi", Today, Gender.Male, Phone, null!, Today);

        Assert.Equal("", p.Address);
    }

    [Theory]
    [InlineData("", "Arta", "Krasniqi")]
    [InlineData("1", "  ", "Krasniqi")]
    [InlineData("1", "Arta", "")]
    [InlineData(null, "Arta", "Krasniqi")]
    [InlineData("1", null, "Krasniqi")]
    [InlineData("1", "Arta", null)]
    public void Register_requires_personal_number_and_names(string? personalNumber, string? firstName, string? lastName)
    {
        Assert.Throws<DomainException>(() =>
            Patient.Register(personalNumber!, firstName!, lastName!, Today, Gender.Female, Phone, "", Today));
    }

    [Fact]
    public void Register_rejects_values_longer_than_the_maximum()
    {
        var tooLongNumber = new string('1', Patient.PersonalNumberMaxLength + 1);
        var tooLongName = new string('a', Patient.FirstNameMaxLength + 1);
        var tooLongLastName = new string('a', Patient.LastNameMaxLength + 1);

        Assert.Throws<DomainException>(() => Patient.Register(tooLongNumber, "Arta", "Krasniqi", Today, Gender.Female, Phone, "", Today));
        Assert.Throws<DomainException>(() => Patient.Register("1", tooLongName, "Krasniqi", Today, Gender.Female, Phone, "", Today));
        Assert.Throws<DomainException>(() => Patient.Register("1", "Arta", tooLongLastName, Today, Gender.Female, Phone, "", Today));
    }

    [Fact]
    public void Register_rejects_a_date_of_birth_in_the_future()
    {
        Assert.Throws<DomainException>(() =>
            Patient.Register("1", "Arta", "Krasniqi", Today.AddDays(1), Gender.Female, Phone, "", Today));
    }

    [Fact]
    public void Register_rejects_an_unknown_gender_and_a_missing_phone()
    {
        Assert.Throws<DomainException>(() => Patient.Register("1", "Arta", "Krasniqi", Today, (Gender)99, Phone, "", Today));
        Assert.Throws<DomainException>(() => Patient.Register("1", "Arta", "Krasniqi", Today, Gender.Female, null!, "", Today));
    }

    [Fact]
    public void VerifyPhone_sets_PhoneVerifiedAt_and_is_idempotent()
    {
        var p = NewPatient();

        p.VerifyPhone(Now);
        p.VerifyPhone(Now.AddHours(1));

        Assert.Equal(Now, p.PhoneVerifiedAt);
        Assert.True(p.IsPhoneVerified);
    }

    [Fact]
    public void ChangePhone_to_another_number_makes_the_phone_unverified()
    {
        var p = NewPatient();
        p.VerifyPhone(Now);

        p.ChangePhone(OtherPhone);

        Assert.Equal(OtherPhone, p.Phone);
        Assert.Null(p.PhoneVerifiedAt);
        Assert.False(p.IsPhoneVerified);
    }

    [Fact]
    public void ChangePhone_to_the_same_number_changes_nothing()
    {
        var p = NewPatient();
        p.VerifyPhone(Now);
        var original = p.Phone;

        p.ChangePhone(PhoneNumber.Parse("+383 44 123-456", "+383"));

        Assert.Same(original, p.Phone);
        Assert.Equal(Now, p.PhoneVerifiedAt);
    }

    [Fact]
    public void ChangePhone_rejects_null()
    {
        var p = NewPatient();

        Assert.Throws<DomainException>(() => p.ChangePhone(null!));
        Assert.Equal(Phone, p.Phone);
    }
}
