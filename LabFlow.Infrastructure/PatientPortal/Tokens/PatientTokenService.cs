using System.Security.Claims;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Dtos;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.Shared.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LabFlow.Infrastructure.PatientPortal.Tokens;

/// <summary>
/// Issues the patient JWT (DDD 0.3, 1.7): HMAC-SHA256 with the key and issuer of the staff token, but the audience
/// <see cref="PatientTokenDefaults.Audience"/>, so neither token is accepted where the other is expected. Claims:
/// <c>sub</c> = patientId and the kind <see cref="PatientTokenDefaults.Kind"/>. No refresh token.
/// </summary>
internal sealed class PatientTokenService : ITokenService
{
    private readonly StaffTokenOptions _options;
    private readonly IClock _clock;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new();

    public PatientTokenService(IOptions<StaffTokenOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;
        _credentials = new SigningCredentials(StaffTokenService.CreateSigningKey(_options), SecurityAlgorithms.HmacSha256);
    }

    public AuthToken IssuePatientToken(int patientId, TimeSpan lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        var now = _clock.UtcNow;
        var expires = now + lifetime;

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, patientId.ToString()),
                new Claim(PatientTokenDefaults.KindClaim, PatientTokenDefaults.Kind)
            ]),
            Issuer = _options.Issuer,
            Audience = PatientTokenDefaults.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = _credentials
        });

        return new AuthToken(token, expires);
    }
}
