namespace LabFlow.Infrastructure.PatientPortal.Sms;

/// <summary>Masks an E.164 number for logs: the first 3 digits (country code) and the last 2 stay, e.g. +383******56.</summary>
internal static class PhoneMask
{
    private const int Kept = 3 + 2;

    public static string Mask(string e164)
    {
        var digits = e164.TrimStart('+');
        return digits.Length <= Kept
            ? "+" + new string('*', digits.Length)
            : $"+{digits[..3]}{new string('*', digits.Length - Kept)}{digits[^2..]}";
    }
}
