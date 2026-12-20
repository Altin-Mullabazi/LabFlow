using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Infrastructure.PatientPortal.Otp;
using LabFlow.Infrastructure.PatientPortal.Persistence;
using LabFlow.Infrastructure.PatientPortal.Tokens;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Infrastructure.PatientPortal;

public static class PatientPortalInfrastructureRegistration
{
    /// <summary>Patient Portal (M1) persistence: the repositories, the report number generator and the one-time password building blocks.</summary>
    public static IServiceCollection AddPatientPortalInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IAnalysisTypeRepository, AnalysisTypeRepository>();
        services.AddScoped<IAnalysisRequestRepository, AnalysisRequestRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IReportNumberGenerator, ReportNumberGenerator>();
        services.AddScoped<ITokenService, PatientTokenService>();

        // One-time passwords: the store runs its statements immediately (not through the unit of work).
        services.AddScoped<IOtpStore, OtpStore>();
        services.AddSingleton<IOtpHasher, OtpHasher>();
        services.AddSingleton<IOtpCodeGenerator, OtpCodeGenerator>();
        return services;
    }
}
