using LabFlow.Domain.PatientPortal.Enums;

namespace LabFlow.Application.PatientPortal.Dtos;

/// <summary>One analysis to add to a new request: the analysis type and its priority.</summary>
public sealed record NewRequestedAnalysis(int AnalysisTypeId, Priority Priority);
