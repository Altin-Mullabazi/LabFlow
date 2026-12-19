using LabFlow.Application.PatientPortal.Queries;
using LabFlow.Application.PatientPortal.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Application.PatientPortal;

public static class PatientPortalApplicationRegistration
{
    /// <summary>Patient Portal (M1) application services and the read-only queries it offers to Lab Processing.</summary>
    public static IServiceCollection AddPatientPortalApplication(this IServiceCollection services)
    {
        services.AddScoped<AnalysisRequestService>();

        // Read-only queries offered to Lab Processing.
        services.AddScoped<IPatientQuery, PatientQuery>();
        services.AddScoped<IRequestedAnalysisQuery, RequestedAnalysisQuery>();
        return services;
    }
}
