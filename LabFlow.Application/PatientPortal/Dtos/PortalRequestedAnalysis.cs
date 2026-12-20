namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>One analysis of a portal request: its type and the name of its status.</summary>
public sealed record PortalRequestedAnalysis(string AnalysisTypeCode, string AnalysisTypeName, string Status);
