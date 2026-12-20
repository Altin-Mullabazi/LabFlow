using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;

namespace LabFlow.Application.PatientPortal.Services;

/// <summary>
/// Patient login with a one-time password sent by SMS (DDD 1.7, 1.11). Anonymous: there is no role check. The caller
/// never learns whether a personal number exists: <see cref="RequestOtp"/> always returns normally and does the same
/// work, and every failure of <see cref="VerifyOtp"/> is the same <see cref="ForbiddenException"/>. Codes, personal
/// numbers and phone numbers never appear in audit rows or messages. The OTP store runs its statements immediately;
/// audit rows are saved through the unit of work.
/// </summary>
public sealed class PortalAuthService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);

    public const string InvalidCode = "The code is not valid or has expired.";

    private readonly IPatientRepository _patients;
    private readonly IOtpStore _otpStore;
    private readonly IOtpHasher _hasher;
    private readonly IOtpCodeGenerator _codes;
    private readonly ISmsSender _sms;
    private readonly ITokenService _tokens;
    private readonly OtpOptions _otp;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly IAuditLog _audit;

    public PortalAuthService(
        IPatientRepository patients,
        IOtpStore otpStore,
        IOtpHasher hasher,
        IOtpCodeGenerator codes,
        ISmsSender sms,
        ITokenService tokens,
        OtpOptions otp,
        IUnitOfWork unitOfWork,
        IClock clock,
        IAuditLog audit)
    {
        _patients = patients;
        _otpStore = otpStore;
        _hasher = hasher;
        _codes = codes;
        _sms = sms;
        _tokens = tokens;
        _otp = otp;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _audit = audit;
    }

    /// <summary>
    /// Sends a login code if the patient exists, the phone is verified and the limits allow it; otherwise silently
    /// does nothing more. The code, salt and hash are made in every case, so the time taken does not depend on the
    /// number either.
    /// </summary>
    public async Task RequestOtp(string personalNumber)
    {
        var subject = RequireValue(personalNumber, "The personal number is required.");
        var now = _clock.UtcNow;

        var code = _codes.Generate();
        var salt = _hasher.NewSalt();
        var hash = _hasher.Hash(code, salt);

        var patient = await _patients.FindByPersonalNumber(subject);
        var latest = await _otpStore.GetLatest(OtpPurpose.PortalLogin, subject);
        var recent = await _otpStore.CountRequestsSince(OtpPurpose.PortalLogin, subject, now.AddHours(-1));

        var eligible = patient is { IsPhoneVerified: true }
                       && (latest is null || !IsLocked(latest, now))
                       && (latest is null || now - latest.CreatedAt >= _otp.MinResendInterval)
                       && recent < _otp.MaxRequestsPerHour;
        if (eligible)
        {
            await _otpStore.Save(OtpChallenge.Create(OtpPurpose.PortalLogin, subject, hash, salt, now, _otp));
            await _sms.Send(patient!.Phone,
                $"LabFlow: kodi juaj i hyrjes eshte {code}. Vlen {_otp.Lifetime.TotalMinutes:0} minuta.");
        }

        // Whether a code was sent is not recorded: the row would tell an auditor nothing the patient cannot see.
        _audit.Record("Portal.OtpRequested", nameof(Patient), patient?.Id);
        await _unitOfWork.SaveChanges();
    }

    /// <summary>Exchanges the latest login code for a patient token; the code can be used once.</summary>
    public async Task<AuthToken> VerifyOtp(string personalNumber, string code)
    {
        var subject = RequireValue(personalNumber, "The personal number is required.");
        RequireValue(code, "The code is required.");
        var now = _clock.UtcNow;

        var patient = await _patients.FindByPersonalNumber(subject);
        if (patient is not { IsPhoneVerified: true })
        {
            await Fail(patient);
        }

        var latest = await _otpStore.GetLatest(OtpPurpose.PortalLogin, subject);
        if (latest is null || !latest.IsActive(now))
        {
            await Fail(patient);
        }

        if (!latest!.Matches(code, _hasher))
        {
            if (await _otpStore.RegisterFailedAttempt(latest.Id, now, _otp.MaxFailedAttempts, _otp.LockDuration))
            {
                _audit.Record("Portal.Locked", nameof(Patient), patient!.Id);
            }

            await Fail(patient);
        }

        if (!await _otpStore.TryConsume(latest.Id, now))
        {
            await Fail(patient);
        }

        _audit.Record("Portal.OtpVerified", nameof(Patient), patient!.Id);
        await _unitOfWork.SaveChanges();
        return _tokens.IssuePatientToken(patient.Id, TokenLifetime);
    }

    /// <summary>Audits the failure of a known patient and throws the one message every failure gives.</summary>
    private async Task Fail(Patient? patient)
    {
        if (patient is not null)
        {
            _audit.Record("Portal.OtpFailed", nameof(Patient), patient.Id);
            await _unitOfWork.SaveChanges();
        }

        throw new ForbiddenException(InvalidCode);
    }

    private static bool IsLocked(OtpChallenge challenge, DateTime now) => challenge.LockedUntil > now;

    private static string RequireValue(string value, string message) =>
        string.IsNullOrWhiteSpace(value) ? throw new ValidationException(message) : value.Trim();
}
