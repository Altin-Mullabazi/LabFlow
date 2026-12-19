using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Application.LabProcessing;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>
/// Real Lab Processing services on PostgreSQL with real Patient Portal data, for service integration tests:
/// one DI scope per caller (its own DbContext and unit of work), a fixed clock and real staff accounts.
/// </summary>
internal sealed class LabProcessingScenario(PostgreSqlFixture db, DateTime now)
{
    public DateTime Now { get; } = now;

    /// <summary>
    /// A scope acting as the given staff member. <paramref name="audit"/> wraps the real audit log, if given.
    /// </summary>
    public IServiceScope Scope(int employeeId, string role, Func<IAuditLog, IAuditLog>? audit = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IClock>(new FixedClock(Now));
        services.AddSingleton<ICurrentUser>(FakeCurrentUser.Staff(employeeId, role));
        services.AddScoped<AuditLog>();
        services.AddScoped<IAuditLog>(sp => audit is null ? sp.GetRequiredService<AuditLog>() : audit(sp.GetRequiredService<AuditLog>()));
        services.AddSingleton<IEventPublisher>(new FakeEventPublisher(new Journal()));
        services.AddStaffAccounts(new ConfigurationBuilder().Build());
        services.AddLabProcessingApplication();
        services.AddLabProcessingInfrastructure();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    public T Service<T>(int employeeId, string role) where T : notnull =>
        Scope(employeeId, role).ServiceProvider.GetRequiredService<T>();

    /// <summary>A real request (patient, analysis type "Blood") and a received Blood sample of the same patient.</summary>
    public async Task<(int SampleId, int RequestedAnalysisId)> ReceivedSampleWithRequestedAnalysis()
    {
        var requestId = await TestPatientPortal.CreateRequest(db);
        await using var ctx = db.NewContext();
        var request = await ctx.Set<AnalysisRequest>().AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == requestId);

        var collector = await TestEmployees.Create(db, EmployeeRole.LabEmployee);
        var sample = Sample.Collect(request.PatientId, "Blood", Now.AddHours(-2), collector,
            "S-T-" + Guid.NewGuid().ToString("N")[..16], Now.AddHours(-2));
        sample.Receive(Now.AddHours(-1));
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();

        return (sample.Id, request.Items.Single().Id);
    }

    /// <summary>An employee with an active staff account.</summary>
    public async Task<int> ActiveEmployee(EmployeeRole role = EmployeeRole.Technician)
    {
        var employeeId = await TestEmployees.Create(db, role);
        using var scope = Scope(employeeId, role.ToString());
        await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>()
            .CreateAccount(employeeId, TestEmployees.NewEmail(), "Correct-Pass-1");
        return employeeId;
    }

    /// <summary>Assign → Start → RecordResult with the real services, on real Patient Portal data.</summary>
    public async Task<RecordedResult> RecordResult()
    {
        var (sampleId, requestedAnalysisId) = await ReceivedSampleWithRequestedAnalysis();
        var technician = await ActiveEmployee();
        var managerId = await TestEmployees.Create(db, EmployeeRole.LabEmployee);

        var processId = await Service<AnalysisProcessService>(managerId, Roles.LabEmployee)
            .AssignAnalysis(sampleId, requestedAnalysisId, technician);
        await Service<AnalysisProcessService>(technician, Roles.Technician).StartProcess(processId);
        var resultId = await Service<ResultService>(technician, Roles.Technician)
            .RecordResult(processId, "5.4", "mmol/L", "3.9-5.6", "Normal");

        return new RecordedResult(sampleId, requestedAnalysisId, technician, managerId, processId, resultId);
    }

    public static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}

internal sealed record RecordedResult(
    int SampleId, int RequestedAnalysisId, int Technician, int ManagerId, int ProcessId, int ResultId);
