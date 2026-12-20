using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Handlers;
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
        services.AddScoped<ReportService>();
        services.AddScoped<PatientService>();
        services.AddScoped<PortalAuthService>();
        services.AddScoped<AnalysisTypeService>();

        // Default; the composition root replaces it with the configured window.
        services.AddSingleton(new RequestMatchOptions());

        // Limits of one-time passwords (defaults of DDD 1.7).
        services.AddSingleton(new OtpOptions());
        services.AddSingleton(new PhoneOptions());

        // Read-only queries offered to Lab Processing.
        services.AddScoped<IPatientQuery, PatientQuery>();
        services.AddScoped<IRequestedAnalysisQuery, RequestedAnalysisQuery>();
        return services;
    }
}
