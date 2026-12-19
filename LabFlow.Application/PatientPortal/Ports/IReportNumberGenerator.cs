namespace LabFlow.Application.PatientPortal.Ports;

/// <summary>Issues unique report numbers in the form <c>RPT-{year}-{number with 5 digits}</c>, e.g. RPT-2026-00001.</summary>
public interface IReportNumberGenerator
{
    Task<string> Next(int year);
}
