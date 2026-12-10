using System.Security.Claims;
using System.Text;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LabFlow.Infrastructure.Shared.Identity;

/// <summary>
/// Issues the staff JWT (DDD 0.7, D13): HMAC-SHA256, the only user claim is <c>sub</c> = employeeId,
/// lifetime from <see cref="StaffTokenOptions.LifetimeMinutes"/> (15 minutes), no refresh token.
/// </summary>
public sealed class StaffTokenService : IStaffTokenService
{
    private readonly StaffTokenOptions _options;
    private readonly IClock _clock;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new();

    public StaffTokenService(IOptions<StaffTokenOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;
        _credentials = new SigningCredentials(CreateSigningKey(_options), SecurityAlgorithms.HmacSha256);
    }

    public StaffToken CreateToken(int employeeId)
    {
        var now = _clock.UtcNow;
        var expires = now.AddMinutes(_options.LifetimeMinutes);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, employeeId.ToString())]),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = _credentials
        });

        return new StaffToken(token, expires);
    }

    /// <summary>The symmetric key from configuration; refuses a missing or short key.</summary>
    public static SymmetricSecurityKey CreateSigningKey(StaffTokenOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Key) || options.Key.Length < StaffTokenOptions.MinimumKeyLength)
        {
            throw new InvalidOperationException(
                $"Jwt:Key must be set (user-secrets or environment) and have at least {StaffTokenOptions.MinimumKeyLength} characters.");
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
    }
}
