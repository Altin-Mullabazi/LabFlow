using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Domain.PatientPortal.ValueObjects;
using LabFlow.Domain.Shared;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// Registration of patients and verification of their phone by staff (DDD 1.3, 1.4, 1.11). Every operation checks the
/// caller's role first. Patient changes are saved through <see cref="IUnitOfWork"/> with their audit row; the OTP store
/// runs its statements immediately and is not part of the unit of work. Audit rows and messages never contain personal
/// data, phone numbers or codes.
/// </summary>
public sealed class PatientService
{
    private static readonly string[] ManageRoles = [Roles.LabEmployee, Roles.Administrator];
    private static readonly string[] FindRoles = [Roles.LabEmployee, Roles.Technician, Roles.Administrator];

    private const string InvalidCode = "The code is not valid.";

    private readonly IPatientRepository _patients;
    private readonly IOtpStore _otpStore;
    private readonly IOtpHasher _hasher;
    private readonly IOtpCodeGenerator _codes;
    private readonly ISmsSender _sms;
    private readonly OtpOptions _otp;
    private readonly PhoneOptions _phone;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLog _audit;

    public PatientService(
        IPatientRepository patients,
        IOtpStore otpStore,
        IOtpHasher hasher,
        IOtpCodeGenerator codes,
        ISmsSender sms,
        OtpOptions otp,
        PhoneOptions phone,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUser currentUser,
        IAuditLog audit)
    {
        _patients = patients;
        _otpStore = otpStore;
        _hasher = hasher;
        _codes = codes;
        _sms = sms;
        _otp = otp;
        _phone = phone;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _currentUser = currentUser;
        _audit = audit;
    }

    /// <returns>The id of the new patient.</returns>
    public async Task<int> RegisterPatient(
        string personalNumber, string firstName, string lastName, DateOnly dateOfBirth, Gender gender, string phone, string address)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var phoneNumber = ParsePhone(phone);
        if (personalNumber is not null && await _patients.FindByPersonalNumber(personalNumber) is not null)
        {
            throw new ConflictException("A patient with this personal number is already registered.");
        }

        var patient = Patient.Register(personalNumber!, firstName, lastName, dateOfBirth, gender, phoneNumber, address,
            DateOnly.FromDateTime(_clock.UtcNow));

        await _unitOfWork.InTransaction(async () =>
        {
            await _patients.Add(patient);
            await _unitOfWork.SaveChanges(); // assigns the id used by the audit row
            _audit.Record("Patient.Register", nameof(Patient), patient.Id);
            await _unitOfWork.SaveChanges();
        });

        return patient.Id;
    }

    /// <summary>Identity data only: no phone and no address (DDD 1.12).</summary>
    public async Task<PatientInfo> FindPatient(string personalNumber)
    {
        StaffRoleGuard.Require(_currentUser, FindRoles);

        if (string.IsNullOrWhiteSpace(personalNumber))
        {
            throw new ValidationException("The personal number is required.");
        }

        var patient = await _patients.FindByPersonalNumber(personalNumber)
            ?? throw new NotFoundException("No patient has this personal number.");
        return new PatientInfo(patient.Id, patient.PersonalNumber, patient.FirstName, patient.LastName,
            patient.DateOfBirth, patient.Gender.ToString());
    }

    /// <summary>A new number must be verified again.</summary>
    public async Task ChangePatientPhone(int patientId, string newPhone)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var patient = await RequirePatient(patientId);
        var phoneNumber = ParsePhone(newPhone);
        var wasVerified = patient.IsPhoneVerified;
        patient.ChangePhone(phoneNumber);

        _audit.Record("Patient.ChangePhone", nameof(Patient), patient.Id,
            wasVerified && !patient.IsPhoneVerified ? "phone verification reset" : null);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>Sends a verification code to the patient's current phone, within the resend and hourly limits.</summary>
    public async Task SendPhoneCode(int patientId)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var patient = await RequirePatient(patientId);
        var subject = Subject(patient);
        var now = _clock.UtcNow;

        var latest = await _otpStore.GetLatest(OtpPurpose.PhoneVerification, subject);
        if (latest is not null && now - latest.CreatedAt < _otp.MinResendInterval)
        {
            throw new ConflictException(
                $"A code was sent less than {_otp.MinResendInterval.TotalSeconds:0} seconds ago; wait before sending another.");
        }

        if (await _otpStore.CountRequestsSince(OtpPurpose.PhoneVerification, subject, now.AddHours(-1)) >= _otp.MaxRequestsPerHour)
        {
            throw new ConflictException($"At most {_otp.MaxRequestsPerHour} codes can be sent per hour; try again later.");
        }

        var code = _codes.Generate();
        var salt = _hasher.NewSalt();
        var challenge = OtpChallenge.Create(OtpPurpose.PhoneVerification, subject, _hasher.Hash(code, salt), salt, now, _otp);
        await _otpStore.Save(challenge);

        await _sms.Send(patient.Phone,
            $"LabFlow: kodi juaj i verifikimit eshte {code}. Vlen {_otp.Lifetime.TotalMinutes:0} minuta.");
    }

    /// <summary>
    /// Verifies the phone with the latest code sent to its current number. Every failure gives the same message, so
    /// the caller learns nothing about why; a wrong code counts as a failed attempt.
    /// </summary>
    public async Task ConfirmPhone(int patientId, string code)
    {
        StaffRoleGuard.Require(_currentUser, ManageRoles);

        var patient = await RequirePatient(patientId);
        var now = _clock.UtcNow;

        var latest = await _otpStore.GetLatest(OtpPurpose.PhoneVerification, Subject(patient));
        if (latest is null || !latest.IsActive(now))
        {
            throw new ValidationException(InvalidCode);
        }

        if (!latest.Matches(code, _hasher))
        {
            await _otpStore.RegisterFailedAttempt(latest.Id, now, _otp.MaxFailedAttempts, _otp.LockDuration);
            throw new ValidationException(InvalidCode);
        }

        if (!await _otpStore.TryConsume(latest.Id, now))
        {
            throw new ValidationException(InvalidCode);
        }

        patient.VerifyPhone(now);
        _audit.Record("Patient.VerifyPhone", nameof(Patient), patient.Id);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>Ties a code to the patient AND the current number: after a phone change older codes no longer match.</summary>
    private static string Subject(Patient patient) => $"{patient.Id}:{patient.Phone.Value}";

    private PhoneNumber ParsePhone(string phone)
    {
        try
        {
            return PhoneNumber.Parse(phone, _phone.DefaultCountryCode);
        }
        catch (DomainException e)
        {
            throw new ValidationException(e.Message);
        }
    }

    private async Task<Patient> RequirePatient(int patientId) =>
        await _patients.GetById(patientId) ?? throw new NotFoundException($"Patient {patientId} does not exist.");
}
