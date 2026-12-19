using System.Security.Cryptography;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Ports;

namespace LabFlow.Infrastructure.PatientPortal.Otp;

/// <summary>Codes of <see cref="OtpOptions.CodeLength"/> digits, each digit from <see cref="RandomNumberGenerator"/>.</summary>
internal sealed class OtpCodeGenerator : IOtpCodeGenerator
{
    private readonly OtpOptions _options;

    public OtpCodeGenerator(OtpOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CodeLength, 1, nameof(options.CodeLength));
        _options = options;
    }

    public string Generate() =>
        string.Create(_options.CodeLength, 0, static (digits, _) =>
        {
            for (var i = 0; i < digits.Length; i++)
            {
                digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
            }
        });
}
