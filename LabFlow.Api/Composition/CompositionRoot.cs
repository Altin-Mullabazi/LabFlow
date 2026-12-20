using LabFlow.Api.Security;
using LabFlow.Application.LabProcessing;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.PatientPortal.Auth;
using LabFlow.Application.PatientPortal.Handlers;
using LabFlow.Domain.LabProcessing.Events;
using LabFlow.Domain.PatientPortal.Events;
using Microsoft.Extensions.DependencyInjection.Extensions;
using LabFlow.Application.Shared;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.PatientPortal.Sms;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;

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
        // ConnectionStrings:LabFlow vjen nga appsettings.json dhe mbishkruhet nga user-secrets ose env.
        var connectionString = configuration.GetConnectionString("LabFlow")
            ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:LabFlow' is not configured.");

        services.AddSharedInfrastructure(connectionString);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IAuditLog, AuditLog>();
        // Handler-at regjistrohen nga modulet me services.AddEventHandler<TEvent, THandler>().
        services.AddSingleton<IEventPublisher, InProcessEventPublisher>();
        // Autentifikimi i stafit: Identity (Infrastructure) + JWT, CurrentUser dhe politikat (Api.Security).
        services.AddStaffAccounts(configuration).AddStaffSecurity(configuration).AddPatientSecurity(configuration);
        // Creates the database and the first administrator at startup, only with Database:InitializeOnStartup=true.
        services.AddDatabaseInitialization(configuration);
        services.AddLabProcessingApplication();
        services.AddLabProcessingInfrastructure();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        services.AddSmsSender(configuration);

        // Patient Portal: the sample-to-request window from configuration replaces the default (one registration).
        services.Replace(ServiceDescriptor.Singleton(new RequestMatchOptions
        {
            WindowDays = configuration.GetValue("Sample:RequestMatchWindowDays", 3)
        }));
        services.Replace(ServiceDescriptor.Singleton(new PhoneOptions
        {
            DefaultCountryCode = configuration.GetValue("Phone:DefaultCountryCode", "+383")!
        }));

        // Patient Portal observers of Lab Processing events (run by InProcessEventPublisher after the save).
        services.AddEventHandler<SampleReceived, SampleReceivedHandler>();
        services.AddEventHandler<AnalysisStarted, AnalysisProgressHandler>();
        services.AddEventHandler<ResultValidated, AnalysisProgressHandler>();
        services.AddEventHandler<ReportIssued, ReportIssuedHandler>();

        return services;
    }
}
