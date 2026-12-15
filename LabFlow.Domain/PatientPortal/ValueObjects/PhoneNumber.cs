using System.Text.RegularExpressions;
using LabFlow.Domain.Shared;

namespace LabFlow.Domain.PatientPortal.ValueObjects;

/// <summary>
/// A phone number in E.164 format (e.g. <c>+38344123456</c>). Two numbers are equal when their
/// <see cref="Value"/> is the same (DDD 1.3).
/// </summary>
public sealed partial class PhoneNumber : IEquatable<PhoneNumber>
{
    private PhoneNumber() { }

    private PhoneNumber(string value)
    {
        Value = value;
    }

    public string Value { get; private set; } = null!;

    /// <summary>
    /// Removes spaces, dashes and parentheses; turns <c>00…</c> into <c>+…</c>; turns a national number
    /// starting with <c>0</c> into <paramref name="countryCode"/> followed by the number without the <c>0</c>.
    /// </summary>
    public static PhoneNumber Parse(string raw, string countryCode)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new DomainException("The phone number is required.");
        }

        var digits = Separators().Replace(raw, "");
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = "+" + digits[2..];
        }
        else if (digits.StartsWith('0'))
        {
            digits = (countryCode ?? "").Trim() + digits[1..];
        }

        if (!E164().IsMatch(digits))
        {
            throw new DomainException($"'{raw}' is not a valid phone number.");
        }

        return new PhoneNumber(digits);
    }

    public bool Equals(PhoneNumber? other) => other is not null && Value == other.Value;

    public override bool Equals(object? obj) => Equals(obj as PhoneNumber);

    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => Value;

    public static bool operator ==(PhoneNumber? left, PhoneNumber? right) => Equals(left, right);

    public static bool operator !=(PhoneNumber? left, PhoneNumber? right) => !Equals(left, right);

    [GeneratedRegex(@"[\s\-()]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164();
}
