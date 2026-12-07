namespace LabFlow.Api.Composition;

/// <summary>
/// Composition root. Vetëm këtu (dhe te Infrastructure.Shared) lejohet të referohen të dy modulet
/// dhe Infrastructure (rregulli M8). Çdo modul shton një metodë <c>Add...</c> që e shkruan pronari i modulit:
/// AddPatientPortalApplication/Infrastructure (M1), AddLabProcessingApplication/Infrastructure (M2).
/// </summary>
public static class CompositionRoot
{
    public static IServiceCollection AddLabFlow(this IServiceCollection services, IConfiguration configuration)
    {
        // TODO (pas miratimit të ndarjes së Shared): AddShared(), AddPatientPortal..., AddLabProcessing...
        return services;
    }
}
