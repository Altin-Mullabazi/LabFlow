using LabFlow.Application.PatientPortal.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Application.PatientPortal;

public static class PatientPortalApplicationRegistration
{
    /// <summary>Patient Portal (M1) application services: the read-only queries offered to Lab Processing.</summary>
    public static IServiceCollection AddPatientPortalApplication(this IServiceCollection services)
    {
        services.AddScoped<IPatientQuery, PatientQuery>();
        services.AddScoped<IRequestedAnalysisQuery, RequestedAnalysisQuery>();
        return services;
    }
}
