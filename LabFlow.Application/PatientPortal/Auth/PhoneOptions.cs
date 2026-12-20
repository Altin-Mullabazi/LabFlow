namespace LabFlow.Application.PatientPortal.Auth;

/// <summary>How phone numbers are read. A plain class, so Application needs no Microsoft.Extensions.Options.</summary>
public sealed class PhoneOptions
{
    /// <summary>Put in front of a national number that starts with 0, e.g. 044 123 456 → +38344123456.</summary>
    public string DefaultCountryCode { get; init; } = "+383";
}
