using System.Text.RegularExpressions;
using LabFlow.Application.LabProcessing;
using LabFlow.Application.LabProcessing.Ports;
using LabFlow.Application.LabProcessing.Services;
using LabFlow.Application.PatientPortal;
using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.PatientPortal;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Application.LabProcessing;
using LabFlow.Tests.Integration.Concurrency;
using LabFlow.Tests.Integration.PatientPortal;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.LabProcessing;

/// <summary>The barcode generator and SampleService with the real infrastructure on PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class SampleServicePersistenceTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Regex BarcodeFormat = new(@"^S-2026-\d{6,}$");

    private readonly PostgreSqlFixture _db;

    public SampleServicePersistenceTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task BarcodeGenerator_issues_different_barcodes_in_the_right_format()
    {
        using var scope = Scope(FakeCurrentUser.Anonymous());
        var generator = scope.ServiceProvider.GetRequiredService<IBarcodeGenerator>();

        var first = await generator.Next();
        var second = await generator.Next();

        Assert.Matches(BarcodeFormat, first);
        Assert.Matches(BarcodeFormat, second);
        Assert.True(Number(second) > Number(first));
    }

    [Fact]
    public async Task BarcodeGenerator_issues_unique_barcodes_under_50_parallel_calls()
    {
        // One scope (so one DbContext) per call, as in 50 parallel requests.
        var scopes = Enumerable.Range(0, 50).Select(_ => Scope(FakeCurrentUser.Anonymous())).ToList();
        try
        {
            var barcodes = await Task.WhenAll(scopes.Select(s => s.ServiceProvider.GetRequiredService<IBarcodeGenerator>().Next()));

            Assert.All(barcodes, b => Assert.Matches(BarcodeFormat, b));
            Assert.Equal(50, barcodes.Distinct().Count());
        }
        finally
        {
            scopes.ForEach(s => s.Dispose());
        }
    }

    [Fact]
    public async Task RegisterSample_saves_the_sample_together_with_its_audit_row()
    {
        var patientId = await TestPatientPortal.CreatePatient(_db);
        var employeeId = await TestEmployees.Create(_db, EmployeeRole.Technician);

        int sampleId;
        using (var scope = Scope(FakeCurrentUser.Staff(employeeId, Roles.Technician)))
        {
            sampleId = await scope.ServiceProvider.GetRequiredService<SampleService>()
                .RegisterSample(patientId, "Blood", Now.AddHours(-1));
        }

        await using var check = _db.NewContext();
        var sample = await check.Set<Sample>().AsNoTracking().SingleAsync(s => s.Id == sampleId);
        Assert.Equal(patientId, sample.PatientId);
        Assert.Equal(employeeId, sample.CollectedByEmployeeId);
        Assert.Equal(SampleStatus.Collected, sample.Status);
        Assert.Matches(BarcodeFormat, sample.Barcode);

        var audit = await check.Set<AuditEntry>().AsNoTracking()
            .SingleAsync(e => e.Action == "SampleRegistered" && e.EntityId == sampleId);
        Assert.Equal(nameof(Sample), audit.EntityType);
        Assert.Equal(employeeId, audit.EmployeeId);
        Assert.Equal(Now, audit.OccurredAt);
    }

    private IServiceScope Scope(ICurrentUser user)
    {
        var services = new ServiceCollection();
        services.AddScoped<LabFlowDbContext>(_ => _db.NewContext());
        services.AddScoped<IUnitOfWork>(sp => UnitOfWork((TestDbContext)sp.GetRequiredService<LabFlowDbContext>()));
        services.AddSingleton<IClock>(new FixedClock(Now));
        services.AddSingleton(user);
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<IEventPublisher>(new FakeEventPublisher(new Journal()));
        services.AddLabProcessingApplication();
        services.AddLabProcessingInfrastructure();
        services.AddPatientPortalApplication();
        services.AddPatientPortalInfrastructure();
        return services.BuildServiceProvider().CreateScope();
    }

    private static long Number(string barcode) => long.Parse(barcode[(barcode.LastIndexOf('-') + 1)..]);
}
