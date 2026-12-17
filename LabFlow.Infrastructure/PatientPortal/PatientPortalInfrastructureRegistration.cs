using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.PatientPortal.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Infrastructure.PatientPortal;

public static class PatientPortalInfrastructureRegistration
{
    /// <summary>Patient Portal (M1) persistence: the repositories built so far.</summary>
    public static IServiceCollection AddPatientPortalInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IAnalysisTypeRepository, AnalysisTypeRepository>();
        services.AddScoped<IAnalysisRequestRepository, AnalysisRequestRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        return services;
    }
}
