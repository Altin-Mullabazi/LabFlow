using System.Security.Cryptography;

namespace LabFlow.Application.LabProcessing;

/// <summary>
/// Temporary passwords for new staff accounts: <see cref="Length"/> characters from a cryptographic random source,
/// with at least one upper-case letter, one lower-case letter, one digit and one symbol. That meets the Identity
/// password policy (StaffAccountsRegistration: at least 10 characters and the default character rules).
/// Characters that are easy to confuse when read aloud or copied (0/O, 1/l/I) are left out.
/// </summary>
public static class TemporaryPassword
{
    public const int Length = 14;

    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%*-_+=?";
    private const string All = Upper + Lower + Digits + Symbols;

    public static string Generate()
    {
        var chars = new char[Length];
        chars[0] = Pick(Upper);
        chars[1] = Pick(Lower);
        chars[2] = Pick(Digits);
        chars[3] = Pick(Symbols);
        for (var i = 4; i < Length; i++)
        {
            chars[i] = Pick(All);
        }

        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    private static char Pick(string from) => from[RandomNumberGenerator.GetInt32(from.Length)];
}
