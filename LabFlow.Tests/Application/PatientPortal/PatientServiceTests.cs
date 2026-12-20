using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;

namespace LabFlow.Tests.Application.PatientPortal;

public class PatientServiceTests
{
    private const int PatientId = 42;
    private const int EmployeeId = 30;
    private const string PersonalNumber = "1234567890";

    private static readonly DateTime Start = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly OtpOptions Otp = new();

    private readonly Journal _journal = new();
    private readonly FakePatientRepository _patients = new();
    private readonly FakeOtpStore _otp = new();
    private readonly FakeOtpHasher _hasher = new();
    private readonly FakeOtpCodeGenerator _codes = new();
    private readonly FakeSmsSender _sms = new();
    private readonly MovableClock _clock = new(Start);
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;

    public PatientServiceTests()
    {
        _unitOfWork = new FakeUnitOfWork(_journal, _patients);
        _audit = new FakeAuditLog(_journal);
    }

    private PatientService Service(ICurrentUser user) =>
        new(_patients, _otp, _hasher, _codes, _sms, Otp, new PhoneOptions(), _unitOfWork, _clock, user, _audit);

    private PatientService As(string role) => Service(FakeCurrentUser.Staff(EmployeeId, role));

    private PatientService AsLabEmployee() => As(Roles.LabEmployee);

    private Patient SeedPatient(bool verified = false)
    {
        var patient = _patients.Seed(PatientId);
        if (verified) patient.VerifyPhone(Start.AddDays(-1));
        return patient;
    }

    private Task<int> Register(string phone = "044 123 456", string personalNumber = PersonalNumber) =>
        AsLabEmployee().RegisterPatient(personalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female, phone, "Prishtina");

    private void AssertNothingChanged()
    {
        Assert.Equal(0, _unitOfWork.Saves);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_sms.Sent);
        Assert.Empty(_otp.Saved);
    }

    // Authorization

    public static TheoryData<string, string> WrongCallers()
    {
        var data = new TheoryData<string, string>();
        foreach (var operation in new[] { "RegisterPatient", "ChangePatientPhone", "SendPhoneCode", "ConfirmPhone" })
        {
            foreach (var who in new[] { Roles.Technician, "Patient", "Anonymous" })
            {
                data.Add(operation, who);
            }
        }

        data.Add("FindPatient", "Patient");
        data.Add("FindPatient", "Anonymous");
        return data;
    }

    [Theory]
    [MemberData(nameof(WrongCallers))]
    public async Task A_caller_without_the_role_is_forbidden_before_anything_is_read(string operation, string who)
    {
        var patient = SeedPatient();
        var service = Service(who switch
        {
            "Patient" => FakeCurrentUser.Patient(PatientId),
            "Anonymous" => FakeCurrentUser.Anonymous(),
            _ => FakeCurrentUser.Staff(EmployeeId, who)
        });

        Func<Task> call = operation switch
        {
            "RegisterPatient" => () => service.RegisterPatient("999", "A", "B", new DateOnly(1990, 1, 1), Gender.Male, "044 000 111", ""),
            "FindPatient" => () => service.FindPatient(patient.PersonalNumber),
            "ChangePatientPhone" => () => service.ChangePatientPhone(PatientId, "049 222 333"),
            "SendPhoneCode" => () => service.SendPhoneCode(PatientId),
            "ConfirmPhone" => () => service.ConfirmPhone(PatientId, "123456"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        await Assert.ThrowsAsync<ForbiddenException>(call);

        AssertNothingChanged();
        Assert.Equal("+38344123456", patient.Phone.Value);
    }

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Technician)]
    [InlineData(Roles.Administrator)]
    public async Task FindPatient_returns_identity_data_only_for_every_staff_role(string role)
    {
        var patient = SeedPatient();

        var info = await As(role).FindPatient(" " + patient.PersonalNumber + " ");

        Assert.Equal(new PatientInfo(PatientId, patient.PersonalNumber, "Test", "Patient", new DateOnly(1990, 1, 1), "Female"), info);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task FindPatient_with_an_empty_personal_number_is_a_ValidationException(string personalNumber)
    {
        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().FindPatient(personalNumber));
    }

    [Fact]
    public async Task FindPatient_of_an_unknown_personal_number_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().FindPatient("0000000000"));
    }

    // RegisterPatient

    [Theory]
    [InlineData(Roles.LabEmployee)]
    [InlineData(Roles.Administrator)]
    public async Task RegisterPatient_saves_the_patient_with_a_normalized_phone_and_audits_without_personal_data(string role)
    {
        var id = await As(role).RegisterPatient(PersonalNumber, "Arta", "Krasniqi", new DateOnly(1990, 5, 1), Gender.Female,
            "044 123 456", "Prishtina");

        var patient = Assert.Single(_patients.Saved);
        Assert.Equal(patient.Id, id);
        Assert.Equal(("+38344123456", false, PersonalNumber), (patient.Phone.Value, patient.IsPhoneVerified, patient.PersonalNumber));
        Assert.Equal(["Begin", "SaveChanges", $"Audit Patient.Register {id}", "SaveChanges", "Commit"], _journal.Entries);
        Assert.Equal(("Patient.Register", nameof(Patient), (int?)id, (string?)null), Assert.Single(_audit.Entries));
    }

    [Fact]
    public async Task RegisterPatient_with_a_registered_personal_number_is_a_Conflict()
    {
        SeedPatient();

        await Assert.ThrowsAsync<ConflictException>(() => Register(personalNumber: $"{PatientId:D10}"));

        Assert.Single(_patients.Saved);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("abc")]
    public async Task RegisterPatient_with_an_invalid_phone_is_a_ValidationException(string phone)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Register(phone));

        Assert.Empty(_patients.Saved);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task RegisterPatient_with_a_future_date_of_birth_is_a_DomainException()
    {
        await Assert.ThrowsAsync<LabFlow.Domain.Shared.DomainException>(() => AsLabEmployee().RegisterPatient(
            PersonalNumber, "A", "B", DateOnly.FromDateTime(Start).AddDays(1), Gender.Other, "044 123 456", ""));
    }

    // ChangePatientPhone

    [Fact]
    public async Task ChangePatientPhone_resets_the_verification_and_audits_it()
    {
        var patient = SeedPatient(verified: true);

        await AsLabEmployee().ChangePatientPhone(PatientId, "049 222 333");

        Assert.Equal(("+38349222333", false), (patient.Phone.Value, patient.IsPhoneVerified));
        Assert.Equal(("Patient.ChangePhone", nameof(Patient), (int?)PatientId, (string?)"phone verification reset"),
            Assert.Single(_audit.Entries));
        Assert.Equal([$"Audit Patient.ChangePhone {PatientId}", "SaveChanges"], _journal.Entries);
    }

    [Fact]
    public async Task ChangePatientPhone_of_an_unverified_phone_audits_without_details()
    {
        SeedPatient();

        await AsLabEmployee().ChangePatientPhone(PatientId, "049 222 333");

        Assert.Null(Assert.Single(_audit.Entries).Details);
    }

    [Fact]
    public async Task ChangePatientPhone_with_an_invalid_number_or_unknown_patient_fails()
    {
        SeedPatient();

        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ChangePatientPhone(PatientId, "12"));
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().ChangePatientPhone(999, "049 222 333"));

        AssertNothingChanged();
    }

    // SendPhoneCode

    [Fact]
    public async Task SendPhoneCode_stores_a_hashed_challenge_for_the_current_number_and_sends_one_SMS_with_the_code()
    {
        var patient = SeedPatient();
        _codes.Next.Enqueue("048213");

        await AsLabEmployee().SendPhoneCode(PatientId);

        var challenge = Assert.Single(_otp.Saved);
        Assert.Equal((OtpPurpose.PhoneVerification, $"{PatientId}:+38344123456", Start.AddMinutes(5)),
            (challenge.Purpose, challenge.Subject, challenge.ExpiresAt));
        Assert.DoesNotContain("048213", challenge.Subject);
        Assert.Equal(_hasher.Hash("048213", challenge.Salt), challenge.Hash);
        var sms = Assert.Single(_sms.Sent);
        Assert.Equal(patient.Phone, sms.To);
        Assert.Matches(@"\b048213\b", sms.Message);
        Assert.Empty(_audit.Entries);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task SendPhoneCode_sends_a_6_digit_code_from_the_real_generator_shape()
    {
        SeedPatient();

        await AsLabEmployee().SendPhoneCode(PatientId);

        Assert.Matches(@"\b\d{6}\b", Assert.Single(_sms.Sent).Message);
    }

    [Fact]
    public async Task SendPhoneCode_again_within_60_seconds_is_a_Conflict()
    {
        SeedPatient();
        await AsLabEmployee().SendPhoneCode(PatientId);

        _clock.Advance(TimeSpan.FromSeconds(59));
        await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().SendPhoneCode(PatientId));

        _clock.Advance(TimeSpan.FromSeconds(1));
        await AsLabEmployee().SendPhoneCode(PatientId);
        Assert.Equal(2, _sms.Sent.Count);
    }

    [Fact]
    public async Task SendPhoneCode_allows_at_most_3_codes_per_hour()
    {
        SeedPatient();
        for (var i = 0; i < 3; i++)
        {
            await AsLabEmployee().SendPhoneCode(PatientId);
            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        var e = await Assert.ThrowsAsync<ConflictException>(() => AsLabEmployee().SendPhoneCode(PatientId));
        Assert.Contains("per hour", e.Message);
        Assert.Equal(3, _sms.Sent.Count);

        _clock.Advance(TimeSpan.FromMinutes(55)); // the first code is now more than an hour old
        await AsLabEmployee().SendPhoneCode(PatientId);
        Assert.Equal(4, _sms.Sent.Count);
    }

    [Fact]
    public async Task SendPhoneCode_for_an_unknown_patient_is_NotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().SendPhoneCode(999));

        AssertNothingChanged();
    }

    // ConfirmPhone

    private async Task<int> SendCode(string code = "123456")
    {
        _codes.Next.Enqueue(code);
        await AsLabEmployee().SendPhoneCode(PatientId);
        return _otp.Saved[^1].Id;
    }

    [Fact]
    public async Task The_right_code_verifies_the_phone_once_and_cannot_be_used_twice()
    {
        var patient = SeedPatient();
        var challengeId = await SendCode("123456");
        _clock.Advance(TimeSpan.FromMinutes(1));

        await AsLabEmployee().ConfirmPhone(PatientId, "123456");

        Assert.Equal(_clock.UtcNow, patient.PhoneVerifiedAt);
        Assert.Equal(_clock.UtcNow, _otp.State(challengeId).ConsumedAt);
        Assert.Equal(("Patient.VerifyPhone", nameof(Patient), (int?)PatientId, (string?)null), Assert.Single(_audit.Entries));
        Assert.Equal(1, _unitOfWork.Saves);

        var e = await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "123456"));
        Assert.Equal("The code is not valid.", e.Message);
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task A_wrong_code_counts_a_failed_attempt_and_gives_the_same_message_without_the_code()
    {
        var patient = SeedPatient();
        var challengeId = await SendCode("123456");

        var e = await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "654321"));

        Assert.Equal("The code is not valid.", e.Message);
        Assert.Equal(1, _otp.State(challengeId).FailedAttempts);
        Assert.False(patient.IsPhoneVerified);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_challenge_so_the_right_code_no_longer_works()
    {
        var patient = SeedPatient();
        var challengeId = await SendCode("123456");

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "000000"));
        }

        Assert.Equal((5, (DateTime?)Start.AddMinutes(15)), (_otp.State(challengeId).FailedAttempts, _otp.State(challengeId).LockedUntil));
        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "123456"));
        Assert.Equal(5, _otp.State(challengeId).FailedAttempts); // a locked challenge counts nothing more
        Assert.False(patient.IsPhoneVerified);
    }

    [Fact]
    public async Task An_expired_code_fails()
    {
        var patient = SeedPatient();
        var challengeId = await SendCode("123456");
        _clock.Advance(Otp.Lifetime);

        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "123456"));

        Assert.False(patient.IsPhoneVerified);
        Assert.Equal(0, _otp.State(challengeId).FailedAttempts);
    }

    [Fact]
    public async Task A_code_sent_before_a_phone_change_no_longer_works()
    {
        var patient = SeedPatient();
        await SendCode("123456");
        await AsLabEmployee().ChangePatientPhone(PatientId, "049 222 333");

        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "123456"));

        Assert.False(patient.IsPhoneVerified);
    }

    [Fact]
    public async Task ConfirmPhone_without_a_code_sent_fails_and_for_an_unknown_patient_is_NotFound()
    {
        SeedPatient();

        await Assert.ThrowsAsync<ValidationException>(() => AsLabEmployee().ConfirmPhone(PatientId, "123456"));
        await Assert.ThrowsAsync<NotFoundException>(() => AsLabEmployee().ConfirmPhone(999, "123456"));
    }
}
