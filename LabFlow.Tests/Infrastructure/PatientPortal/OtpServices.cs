using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Infrastructure.PatientPortal;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Tests.Infrastructure.PatientPortal;

/// <summary>The OTP classes are internal: tests resolve them through the real registration.</summary>
internal static class OtpServices
{
    public static T Get<T>(OtpOptions? options = null) where T : notnull
    {
        var services = new ServiceCollection();
        services.AddSingleton(options ?? new OtpOptions());
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().GetRequiredService<T>();
    }
}
