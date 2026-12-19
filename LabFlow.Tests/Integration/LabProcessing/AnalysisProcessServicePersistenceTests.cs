using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Application.Shared.Exceptions;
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
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>AnalysisProcessService with the real infrastructure and real Patient Portal data on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AnalysisProcessServicePersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlFixture _db;

    public AnalysisProcessServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task AssignAnalysis_saves_the_process_with_its_audit_row_and_increments_the_sample_version()
    {
        var (sampleId, requestedAnalysisId) = await ReceivedSampleWithRequestedAnalysis();
        var technicianId = await ActiveTechnician();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var versionBefore = await SampleVersion(sampleId);

        int processId;
        using (var scope = Scope(managerId, Roles.LabEmployee))
        {
            processId = await Service(scope).AssignAnalysis(sampleId, requestedAnalysisId, technicianId);
        }

        await using var check = _db.NewContext();
        var process = await check.Set<AnalysisProcess>().AsNoTracking().SingleAsync(p => p.Id == processId);
        Assert.Equal((sampleId, requestedAnalysisId, technicianId, ProcessStatus.Assigned, true),
            (process.SampleId, process.RequestedAnalysisId, process.EmployeeId, process.Status, process.IsOpen));
        Assert.Equal(versionBefore + 1, await SampleVersion(sampleId));

        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .SingleAsync(e => e.Action == "AnalysisAssigned" && e.EntityId == processId);
        Assert.Equal(nameof(AnalysisProcess), audit.EntityType);
        Assert.Equal(managerId, audit.EmployeeId);
    }

    [Fact]
    public async Task Two_parallel_assignments_of_the_same_analysis_one_gets_ConflictException()
    {
        var (sampleId, requestedAnalysisId) = await ReceivedSampleWithRequestedAnalysis();
        var first = await ActiveTechnician();
        var second = await ActiveTechnician();
        var managerId = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);

        using var scopeA = Scope(managerId, Roles.LabEmployee);
        using var scopeB = Scope(managerId, Roles.LabEmployee);
        var outcomes = await Task.WhenAll(
            Capture(() => Service(scopeA).AssignAnalysis(sampleId, requestedAnalysisId, first)),
            Capture(() => Service(scopeB).AssignAnalysis(sampleId, requestedAnalysisId, second)));

        Assert.Single(outcomes, o => o is null);
        Assert.Single(outcomes, o => o is ConflictException);

        await using var check = _db.NewContext();
        Assert.Equal(1, await check.Set<AnalysisProcess>().CountAsync(p => p.RequestedAnalysisId == requestedAnalysisId));
        Assert.Equal(1, await check.Set<AuditEntry>().CountAsync(e =>
            e.Action == "AnalysisAssigned" && e.Details!.Contains($"requested analysis {requestedAnalysisId},")));
    }

    /// <summary>A real request (patient, analysis type "Blood") and a received Blood sample of the same patient.</summary>
    private async Task<(int SampleId, int RequestedAnalysisId)> ReceivedSampleWithRequestedAnalysis()
    {
        var requestId = await TestPatientPortal.CreateRequest(_db);
        await using var ctx = _db.NewContext();
        var request = await ctx.Set<AnalysisRequest>().AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == requestId);

        var collector = await TestEmployees.Create(_db, EmployeeRole.LabEmployee);
        var sample = Sample.Collect(request.PatientId, "Blood", Now.AddHours(-2), collector,
            "S-T-" + Guid.NewGuid().ToString("N")[..16], Now.AddHours(-2));
        sample.Receive(Now.AddHours(-1));
        ctx.Add(sample);
        await UnitOfWork(ctx).SaveChanges();

        return (sample.Id, request.Items.Single().Id);
    }

    /// <summary>A technician with an active staff account.</summary>
    private async Task<int> ActiveTechnician()
    {
        var employeeId = await TestEmployees.Create(_db, EmployeeRole.Technician);
        using var scope = Scope(employeeId, Roles.Technician);
        await scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>()
            .CreateAccount(employeeId, TestEmployees.NewEmail(), "Correct-Pass-1");
        return employeeId;
    }

    private async Task<int> SampleVersion(int sampleId)
    {
        await using var ctx = _db.NewContext();
        return (await ctx.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == sampleId)).Version;
    }

    private static async Task<Exception?> Capture(Func<Task> action)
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

    private IServiceScope Scope(int employeeId, string role)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IClock>(new FixedClock(Now));
        services.AddSingleton<ICurrentUser>(FakeCurrentUser.Staff(employeeId, role));
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<IEventPublisher>(new FakeEventPublisher(new Journal()));
        services.AddStaffAccounts(new ConfigurationBuilder().Build());
        services.AddLabProcessingApplication();
        services.AddLabProcessingInfrastructure();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static AnalysisProcessService Service(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<AnalysisProcessService>();
}
