using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.Shared.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace LabFlow.Tests.Infrastructure.Shared.Identity;

public class StaffTokenServiceTests
{
    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow { get; } = now;
    }

    public static StaffTokenOptions Options() => new() { Key = new string('k', 48) };

    [Fact]
    public async Task The_token_carries_only_the_employee_id_and_expires_after_15_minutes()
    {
        var now = DateTime.UtcNow;
        var options = Options();
        var service = new StaffTokenService(Microsoft.Extensions.Options.Options.Create(options), new FixedClock(now));

        var token = service.CreateToken(42);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.AccessToken, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = StaffTokenService.CreateSigningKey(options)
        });
        Assert.True(result.IsValid, result.Exception?.Message);

        var jwt = new JsonWebToken(token.AccessToken);
        Assert.Equal("42", jwt.Subject);
        var userClaims = jwt.Claims.Select(c => c.Type).Except(["iss", "aud", "exp", "iat", "nbf"]);
        Assert.Equal(["sub"], userClaims);
        Assert.Equal(now.AddMinutes(15), token.ExpiresAtUtc);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(now.AddMinutes(15)).ToUnixTimeSeconds()).UtcDateTime, jwt.ValidTo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-key")]
    public void A_missing_or_short_key_is_refused(string key)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new StaffTokenOptions { Key = key });

        Assert.Throws<InvalidOperationException>(() => new StaffTokenService(options, new FixedClock(DateTime.UtcNow)));
    }
}
