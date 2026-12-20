namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>A patient access token; there is no refresh token, after expiry the patient logs in again.</summary>
public sealed record AuthToken(string AccessToken, DateTime ExpiresAtUtc);
