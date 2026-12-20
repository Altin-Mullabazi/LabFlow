using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using LabFlow.Api.Composition;
using LabFlow.Application.PatientPortal.Ports;
using LabFlow.Application.PatientPortal.Services;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Domain.PatientPortal.Entities;
using LabFlow.Domain.PatientPortal.Enums;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Application.LabProcessing;
using LabFlow.Tests.Application.PatientPortal;
using LabFlow.Tests.Application.Shared.Auth;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace LabFlow.Tests.Integration.Shared;

/// <summary>
/// DemoDataSeeder through DatabaseInitializer, on the real composition root and PostgreSQL. Each test uses a database
/// of its own, which EnsureCreated creates, so every test starts from an empty database. SMS is faked.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class DemoDataSeederTests
{
    private readonly PostgreSqlFixture _fixture;
    private readonly string _connectionString;
    private readonly FakeSmsSender _sms = new();
    private readonly LogCapture _logs = new();

    public DemoDataSeederTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = "demo_" + Guid.NewGuid().ToString("N")[..12]
        }.ConnectionString;
    }

    [Fact]
    public async Task Seeding_an_empty_database_creates_staff_patients_an_issued_report_and_a_request_in_progress()
    {
        await using var services = Services(Environments.Development, seedDemoData: "true");

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<LabFlowDbContext>();

        // Staff: the administrator plus three demo accounts that can log in.
        var auth = new StaffAuthService(sp.GetRequiredService<IStaffAccountGateway>(), new FakeStaffTokenService());
        foreach (var email in new[] { DemoDataSeeder.LabEmployeeEmail, DemoDataSeeder.Technician1Email, DemoDataSeeder.Technician2Email })
        {
            Assert.True((await auth.Login(email, DemoDataSeeder.DemoPassword)).Succeeded, email);
        }

        var employees = await db.Set<Employee>().ToDictionaryAsync(e => e.Email);
        Assert.Equal(4, employees.Count);
        Assert.Equal(EmployeeRole.LabEmployee, employees[DemoDataSeeder.LabEmployeeEmail].Role);
        Assert.Equal(EmployeeRole.Technician, employees[DemoDataSeeder.Technician1Email].Role);
        Assert.Equal(EmployeeRole.Technician, employees[DemoDataSeeder.Technician2Email].Role);
        var tech1 = employees[DemoDataSeeder.Technician1Email].Id;
        var tech2 = employees[DemoDataSeeder.Technician2Email].Id;

        Assert.Equal(["CBC", "GLU", "URI"], await db.Set<AnalysisType>().Select(t => t.Code).OrderBy(c => c).ToListAsync());

        var patients = await db.Set<Patient>().ToDictionaryAsync(p => p.PersonalNumber);
        Assert.Equal(2, patients.Count);
        Assert.All(patients.Values, p => Assert.True(p.IsPhoneVerified));
        Assert.Equal("+38344123456", patients[DemoDataSeeder.FirstPatientPersonalNumber].Phone.Value);
        Assert.Equal("+38344765432", patients[DemoDataSeeder.SecondPatientPersonalNumber].Phone.Value);

        // First patient: completed request, validated results by another employee, one issued report.
        var year = DateTime.UtcNow.Year;
        var firstRequest = await db.Set<AnalysisRequest>().Include(r => r.Items)
            .SingleAsync(r => r.PatientId == patients[DemoDataSeeder.FirstPatientPersonalNumber].Id);
        Assert.Equal(RequestStatus.Completed, firstRequest.Status);
        Assert.Equal(2, firstRequest.Items.Count);

        var firstSample = await db.Set<Sample>().SingleAsync(s => s.PatientId == firstRequest.PatientId);
        Assert.Equal($"S-{year}-000001", firstSample.Barcode);

        var reportId = (await db.Set<Report>().SingleAsync()).Id;
        var report = (await sp.GetRequiredService<IReportRepository>().GetById(reportId))!;
        Assert.Equal((ReportStatus.Issued, $"RPT-{year}-00001", firstRequest.Id),
            (report.Status, report.ReportNumber, report.RequestId));

        var processes = await db.Set<AnalysisProcess>().Include(p => p.Result)
            .Where(p => p.SampleId == firstSample.Id).ToListAsync();
        Assert.Equal(2, processes.Count);
        Assert.Equal(report.ResultIds, processes.Select(p => p.Result!.Id).Order().ToList());
        Assert.All(processes, p =>
        {
            Assert.Equal(tech1, p.EmployeeId);
            Assert.Equal(ResultStatus.Validated, p.Result!.Status);
            Assert.Equal(tech2, p.Result.ValidatedByEmployeeId);
            Assert.NotNull(p.Result.Unit);
            Assert.NotNull(p.Result.NormalRange);
        });

        // Second patient: sample received, one assigned process, no report.
        var secondRequest = await db.Set<AnalysisRequest>().Include(r => r.Items)
            .SingleAsync(r => r.PatientId == patients[DemoDataSeeder.SecondPatientPersonalNumber].Id);
        Assert.NotEqual(RequestStatus.Completed, secondRequest.Status);
        Assert.Equal(RequestedAnalysisStatus.SampleReceived, Assert.Single(secondRequest.Items).Status);
        var secondSample = await db.Set<Sample>().SingleAsync(s => s.PatientId == secondRequest.PatientId);
        Assert.Equal(SampleStatus.Received, secondSample.Status);
        Assert.Equal(ProcessStatus.Assigned,
            (await db.Set<AnalysisProcess>().SingleAsync(p => p.SampleId == secondSample.Id)).Status);
        Assert.Empty(await sp.GetRequiredService<IReportRepository>().ListByRequest(secondRequest.Id));

        Assert.Contains(_logs.Messages, m => m ==
            $"Demo data created. Patient personal numbers: 1234567890, 1987654321; staff password: {DemoDataSeeder.DemoPassword}");
    }

    [Fact]
    public async Task A_second_start_creates_no_duplicates()
    {
        await using (var first = Services(Environments.Development, seedDemoData: "true"))
        {
            await Initializer(first).StartAsync(CancellationToken.None);
        }

        await using var services = Services(Environments.Development, seedDemoData: "true");
        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        Assert.Equal(4, await db.Set<Employee>().CountAsync());
        Assert.Equal(4, await db.Set<StaffUser>().CountAsync());
        Assert.Equal(3, await db.Set<AnalysisType>().CountAsync());
        Assert.Equal(2, await db.Set<Patient>().CountAsync());
        Assert.Equal(2, await db.Set<AnalysisRequest>().CountAsync());
        Assert.Equal(2, await db.Set<Sample>().CountAsync());
        Assert.Equal(3, await db.Set<AnalysisProcess>().CountAsync());
        Assert.Equal(1, await db.Set<Report>().CountAsync());
    }

    [Theory]
    [InlineData("Production", "true")]
    [InlineData("Staging", "true")]
    [InlineData("Development", "false")]
    [InlineData("Development", null)]
    public async Task Outside_Development_or_without_the_flag_it_does_nothing(string environment, string? seedDemoData)
    {
        await using var services = Services(environment, seedDemoData);

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        Assert.Equal(1, await db.Set<Employee>().CountAsync()); // only the administrator
        Assert.Equal(0, await db.Set<Patient>().CountAsync());
        Assert.Equal(0, await db.Set<AnalysisType>().CountAsync());
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("Demo data") || m.Contains(DemoDataSeeder.DemoPassword));
    }

    [Fact]
    public async Task A_demo_patient_logs_into_the_portal_and_reads_the_issued_report()
    {
        await using var services = Services(Environments.Development, seedDemoData: "true");
        await Initializer(services).StartAsync(CancellationToken.None);
        const string personalNumber = DemoDataSeeder.FirstPatientPersonalNumber;

        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PortalAuthService>().RequestOtp(personalNumber);
        }

        var code = Regex.Match(Assert.Single(_sms.Sent).Message, @"\b\d{6}\b").Value;
        await using (var scope = services.CreateAsyncScope())
        {
            var token = await scope.ServiceProvider.GetRequiredService<PortalAuthService>().VerifyOtp(personalNumber, code);
            Assert.False(string.IsNullOrEmpty(token.AccessToken));
        }

        await using var patientScope = services.CreateAsyncScope();
        var sp = patientScope.ServiceProvider;
        var patientId = (await sp.GetRequiredService<LabFlowDbContext>().Set<Patient>()
            .SingleAsync(p => p.PersonalNumber == personalNumber)).Id;
        ((SwitchableCurrentUser)sp.GetRequiredService<ICurrentUser>()).User = FakeCurrentUser.Patient(patientId);
        var reports = sp.GetRequiredService<ReportService>();

        var summary = Assert.Single(await reports.GetMyReports());
        var detail = await reports.GetMyReport(summary.ReportId);

        Assert.Equal($"RPT-{DateTime.UtcNow.Year}-00001", detail.ReportNumber);
        Assert.Equal(["CBC", "GLU"], detail.Results.Select(r => r.AnalysisTypeCode).Order().ToList());
        var glucose = detail.Results.Single(r => r.AnalysisTypeCode == "GLU");
        Assert.Equal(("5.4", "mmol/L", "3.9-6.1"), (glucose.Value, glucose.Unit, glucose.NormalRange));
    }

    private ServiceProvider Services(string environment, string? seedDemoData)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LabFlow"] = _connectionString,
                ["Jwt:Key"] = "test-only-signing-key-0123456789-abcdefghij",
                ["Database:InitializeOnStartup"] = "true",
                ["Database:SeedDemoData"] = seedDemoData,
                ["Admin:Email"] = "admin@labflow.test",
                ["Admin:Password"] = "Admin-Pass-123!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging(b => b.AddProvider(_logs));
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(environment));
        services.AddLabFlow(configuration);
        services.Replace(ServiceDescriptor.Singleton<ISmsSender>(_sms));
        services.Replace(ServiceDescriptor.Scoped<ICurrentUser, SwitchableCurrentUser>());
        return services.BuildServiceProvider();
    }

    private static DatabaseInitializer Initializer(IServiceProvider services) =>
        services.GetServices<IHostedService>().OfType<DatabaseInitializer>().Single();

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "LabFlow.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>The caller of a scope; anonymous until a test sets it.</summary>
    private sealed class SwitchableCurrentUser : ICurrentUser
    {
        public ICurrentUser User { get; set; } = FakeCurrentUser.Anonymous();
        public UserKind Kind => User.Kind;
        public int? PatientId => User.PatientId;
        public int? EmployeeId => User.EmployeeId;
        public string? Role => User.Role;
        public bool HasPermission(string name) => User.HasPermission(name);
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _messages.Enqueue(formatter(state, exception));
            if (exception is not null) _messages.Enqueue(exception.ToString());
        }

        public void Dispose() { }
    }
}
