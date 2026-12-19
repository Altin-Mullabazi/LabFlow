using LabFlow.Application.LabProcessing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace LabFlow.Application.LabProcessing;

public static class LabProcessingApplicationRegistration
{
    /// <summary>Lab Processing (M2) application services.</summary>
    public static IServiceCollection AddLabProcessingApplication(this IServiceCollection services)
    {
        services.AddScoped<SampleService>();
        services.AddScoped<AnalysisProcessService>();
        services.AddScoped<ResultService>();
        return services;
    }
}
