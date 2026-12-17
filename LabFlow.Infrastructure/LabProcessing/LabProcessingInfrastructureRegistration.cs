using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.Shared.Auth;
using LabFlow.Infrastructure.LabProcessing.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Infrastructure.LabProcessing;

public static class LabProcessingInfrastructureRegistration
{
    /// <summary>Lab Processing (M2) persistence: repositories and the reader of Employee.Role.</summary>
    public static IServiceCollection AddLabProcessingInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IEmployeeRoleReader, EmployeeRoleReader>();
        services.AddScoped<ISampleRepository, SampleRepository>();
        services.AddScoped<IAnalysisProcessRepository, AnalysisProcessRepository>();
        services.AddScoped<IBarcodeGenerator, BarcodeGenerator>();
        return services;
    }
}
