using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Tests.Application.LabProcessing;
using Xunit;

namespace LabFlow.Tests.Application.PatientPortal;

public class PortalAuthServiceTests
{
    private const int Known = 42;          // verified phone
    private const int Unverified = 43;
    private static readonly string KnownNumber = $"{Known:D10}";
    private static readonly string UnverifiedNumber = $"{Unverified:D10}";
    private const string UnknownNumber = "9999999999";
    private const string Code = "482913";

    private static readonly DateTime Start = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly OtpOptions Otp = new();

    private readonly Journal _journal = new();
    private readonly FakePatientRepository _patients = new();
    private readonly FakeOtpStore _otp = new();
    private readonly FakeOtpHasher _hasher = new();
    private readonly FakeOtpCodeGenerator _codes = new();
    private readonly FakeSmsSender _sms = new();
    private readonly FakeTokenService _tokens = new();
    private readonly MovableClock _clock = new(Start);
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAuditLog _audit;
    private readonly PortalAuthService _service;

    public PortalAuthServiceTests()
    {
        _unitOfWork = new FakeUnitOfWork(_journal, _patients);
        _audit = new FakeAuditLog(_journal);
        _service = new PortalAuthService(_patients, _otp, _hasher, _codes, _sms, _tokens, Otp, _unitOfWork, _clock, _audit);
        _patients.Seed(Known).VerifyPhone(Start.AddDays(-1));
        _patients.Seed(Unverified);
    }

    private async Task Request(string number, string code = Code)
    {
        _codes.Next.Enqueue(code);
        await _service.RequestOtp(number);
    }

    private int LatestChallengeId => _otp.Saved[^1].Id;

    private void AssertNoSecretsInAudit()
    {
        Assert.All(_audit.Entries, e =>
        {
            Assert.Null(e.Details);
            Assert.Equal(nameof(Patient), e.EntityType);
        });
        Assert.DoesNotContain(_journal.Entries, line => line.Contains(Code) || line.Contains(KnownNumber));
    }

    // RequestOtp

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RequestOtp_without_a_personal_number_is_a_ValidationException(string number)
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.RequestOtp(number));
    }

    [Fact]
    public async Task RequestOtp_behaves_the_same_for_known_unknown_and_unverified_numbers_and_sends_only_to_the_eligible_one()
    {
        foreach (var number in new[] { UnknownNumber, UnverifiedNumber, " " + KnownNumber + " " })
        {
            var hashesBefore = _codes.Next.Count;
            await Request(number); // returns normally in every case
            Assert.Equal(hashesBefore, _codes.Next.Count); // a code was generated in every case
        }

        var sms = Assert.Single(_sms.Sent);
        Assert.Equal(_patients.Saved.Single(p => p.Id == Known).Phone, sms.To);
        Assert.Contains(Code, sms.Message);
        var challenge = Assert.Single(_otp.Saved);
        Assert.Equal((OtpPurpose.PortalLogin, KnownNumber), (challenge.Purpose, challenge.Subject));
        Assert.Equal(_hasher.Hash(Code, challenge.Salt), challenge.Hash);

        Assert.Equal(["Portal.OtpRequested", "Portal.OtpRequested", "Portal.OtpRequested"], _audit.Entries.Select(e => e.Action));
        Assert.Equal([null, Unverified, Known], _audit.Entries.Select(e => e.EntityId));
        Assert.Equal(3, _unitOfWork.Saves);
        AssertNoSecretsInAudit();
    }

    [Fact]
    public async Task RequestOtp_again_within_60_seconds_sends_nothing_but_returns_normally()
    {
        await Request(KnownNumber);
        _clock.Advance(TimeSpan.FromSeconds(59));
        await Request(KnownNumber);
        Assert.Single(_sms.Sent);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await Request(KnownNumber);
        Assert.Equal(2, _sms.Sent.Count);
    }

    [Fact]
    public async Task RequestOtp_sends_at_most_3_codes_per_hour()
    {
        for (var i = 0; i < 4; i++)
        {
            await Request(KnownNumber);
            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        Assert.Equal(3, _sms.Sent.Count);

        _clock.Advance(TimeSpan.FromMinutes(55));
        await Request(KnownNumber);
        Assert.Equal(4, _sms.Sent.Count);
    }

    [Fact]
    public async Task RequestOtp_sends_nothing_while_the_latest_challenge_is_locked()
    {
        await Request(KnownNumber);
        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(KnownNumber, "000000"));
        }

        _clock.Advance(TimeSpan.FromMinutes(2));
        await Request(KnownNumber);

        Assert.Single(_sms.Sent);
    }

    // VerifyOtp

    [Fact]
    public async Task The_right_code_gives_a_token_once_and_cannot_be_reused()
    {
        await Request(KnownNumber);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var token = await _service.VerifyOtp(KnownNumber, Code);

        Assert.Equal("token-42", token.AccessToken);
        Assert.Equal([(Known, TimeSpan.FromMinutes(15))], _tokens.Issued);
        Assert.Equal(_clock.UtcNow, _otp.State(LatestChallengeId).ConsumedAt);
        Assert.Equal("Portal.OtpVerified", _audit.Entries[^1].Action);

        var e = await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(KnownNumber, Code));
        Assert.Equal(PortalAuthService.InvalidCode, e.Message);
        Assert.Single(_tokens.Issued);
        AssertNoSecretsInAudit();
    }

    [Fact]
    public async Task A_wrong_code_counts_an_attempt_and_the_5th_locks_with_a_Portal_Locked_audit()
    {
        await Request(KnownNumber);

        for (var i = 1; i <= 5; i++)
        {
            var e = await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(KnownNumber, "000000"));
            Assert.Equal(PortalAuthService.InvalidCode, e.Message);
            Assert.Equal(i, _otp.State(LatestChallengeId).FailedAttempts);
        }

        Assert.Equal(Start.AddMinutes(15), _otp.State(LatestChallengeId).LockedUntil);
        var actions = _audit.Entries.Select(e => e.Action).Skip(1).ToList();
        Assert.Equal(5, actions.Count(a => a == "Portal.OtpFailed"));
        Assert.Equal(1, actions.Count(a => a == "Portal.Locked"));
        Assert.Equal("Portal.Locked", actions[^2]); // recorded with the 5th failure

        await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(KnownNumber, Code));
        Assert.Empty(_tokens.Issued);
        AssertNoSecretsInAudit();
    }

    public static TheoryData<string> Failures() => ["unknown", "unverified", "no challenge", "expired", "locked", "consumed", "wrong"];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Every_failure_gives_the_same_Forbidden_message_without_the_code(string failure)
    {
        var number = failure switch { "unknown" => UnknownNumber, "unverified" => UnverifiedNumber, _ => KnownNumber };
        if (failure is not ("unknown" or "unverified" or "no challenge")) await Request(KnownNumber);
        switch (failure)
        {
            case "expired":
                _clock.Advance(Otp.Lifetime);
                break;
            case "locked":
                for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(number, "000000"));
                break;
            case "consumed":
                await _service.VerifyOtp(number, Code);
                break;
        }

        var e = await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(number, failure == "wrong" ? "111111" : Code));

        Assert.Equal(PortalAuthService.InvalidCode, e.Message);
        Assert.DoesNotContain(Code, e.Message);
        Assert.Equal(failure == "consumed" ? 1 : 0, _tokens.Issued.Count);
        AssertNoSecretsInAudit();
    }

    [Fact]
    public async Task A_failure_for_an_unknown_number_writes_no_audit_row_and_one_for_a_known_patient_does()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(UnknownNumber, Code));
        Assert.Empty(_audit.Entries);

        await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp(UnverifiedNumber, Code));
        Assert.Equal(("Portal.OtpFailed", (int?)Unverified), (_audit.Entries.Single().Action, _audit.Entries.Single().EntityId));
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task A_code_for_one_number_does_not_log_in_another()
    {
        _patients.Seed(44).VerifyPhone(Start);
        await Request(KnownNumber);

        await Assert.ThrowsAsync<ForbiddenException>(() => _service.VerifyOtp($"{44:D10}", Code));
    }

    [Theory]
    [InlineData("", Code)]
    [InlineData("0000000042", "")]
    public async Task VerifyOtp_without_a_number_or_code_is_a_ValidationException(string number, string code)
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.VerifyOtp(number, code));
    }
}
