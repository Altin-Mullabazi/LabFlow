using LabFlow.Application.LabProcessing.Queries;
using LabFlow.Application.LabProcessing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Application.LabProcessing;

public static class LabProcessingApplicationRegistration
{
    /// <summary>Lab Processing (M2) application services and the read-only queries it offers to other modules.</summary>
    public static IServiceCollection AddLabProcessingApplication(this IServiceCollection services)
    {
        services.AddScoped<SampleService>();
        services.AddScoped<AnalysisProcessService>();
        services.AddScoped<ResultService>();
        services.AddScoped<EmployeeService>();

        // Read-only queries offered to the Patient Portal.
        services.AddScoped<IResultQuery, ResultQuery>();
        services.AddScoped<IAnalysisProgressQuery, AnalysisProgressQuery>();
        return services;
    }
}
