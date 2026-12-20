using System.Collections.Concurrent;
using LabFlow.Api.Composition;
using LabFlow.Application.Shared.Auth;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Application.Shared.Auth;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace LabFlow.Tests.Integration.Shared;

/// <summary>
/// DatabaseInitializer on PostgreSQL. Each test uses a database of its own on the shared container, which does not
/// exist yet (EnsureCreated creates it), so every test starts from an empty database.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class DatabaseInitializerTests
{
    private const string AdminEmail = "admin@labflow.test";
    private const string AdminPassword = "Admin-Pass-123!";

    private readonly PostgreSqlFixture _fixture;
    private readonly string _connectionString;
    private readonly LogCapture _logs = new();

    public DatabaseInitializerTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = "init_" + Guid.NewGuid().ToString("N")[..12]
        }.ConnectionString;
    }

    [Fact]
    public async Task On_an_empty_database_it_creates_the_schema_and_an_administrator_who_can_log_in()
    {
        await using var services = Services(Settings(withAdmin: true));

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        var admin = await db.Set<Employee>().SingleAsync();
        Assert.Equal(("ADMIN-0001", "Administrator", AdminEmail, "Administrator"),
            (admin.PersonalNumber, admin.FullName, admin.Email, admin.Role.ToString()));

        var gateway = scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>();
        var login = await new StaffAuthService(gateway, new FakeStaffTokenService()).Login(AdminEmail, AdminPassword);
        Assert.True(login.Succeeded);
        var state = await gateway.GetAccountState(admin.Id);
        Assert.NotNull(state);
        Assert.Equal((Roles.Administrator, true), (state.Role, state.IsActive));

        // The sequences come with the schema.
        Assert.Equal(1, await db.Database.SqlQuery<long>($"SELECT nextval('sample_barcode_seq') AS \"Value\"").SingleAsync());
        Assert.Equal(1, await db.Database.SqlQuery<long>($"SELECT nextval('report_number_seq') AS \"Value\"").SingleAsync());

        Assert.DoesNotContain(_logs.Messages, m => m.Contains(AdminPassword));
    }

    [Fact]
    public async Task Personal_number_and_full_name_come_from_configuration_when_set()
    {
        var settings = Settings(withAdmin: true);
        settings["Admin:PersonalNumber"] = "1234567890";
        settings["Admin:FullName"] = "Lab Director";
        await using var services = Services(settings);

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var admin = await scope.ServiceProvider.GetRequiredService<LabFlowDbContext>().Set<Employee>().SingleAsync();
        Assert.Equal(("1234567890", "Lab Director"), (admin.PersonalNumber, admin.FullName));
    }

    [Fact]
    public async Task A_second_start_on_the_same_database_changes_nothing()
    {
        await using (var first = Services(Settings(withAdmin: true)))
        {
            await Initializer(first).StartAsync(CancellationToken.None);
        }

        await using var services = Services(Settings(withAdmin: true));
        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        Assert.Equal(1, await db.Set<Employee>().CountAsync());
        Assert.Equal(1, await db.Set<StaffUser>().CountAsync());
        Assert.True((await new StaffAuthService(scope.ServiceProvider.GetRequiredService<IStaffAccountGateway>(),
            new FakeStaffTokenService()).Login(AdminEmail, AdminPassword)).Succeeded);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Without_Admin_Email_or_Admin_Password_only_the_schema_is_created(bool withEmail, bool withPassword)
    {
        var settings = Settings(withAdmin: false);
        if (withEmail) settings["Admin:Email"] = AdminEmail;
        if (withPassword) settings["Admin:Password"] = AdminPassword;
        await using var services = Services(settings);

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        Assert.Equal(0, await db.Set<Employee>().CountAsync());
        Assert.Equal(0, await db.Set<StaffUser>().CountAsync());
        Assert.Contains("Administratori nuk u krijua: Admin:Email ose Admin:Password mungon", _logs.Messages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task Without_the_flag_it_does_nothing(string? flag)
    {
        var settings = Settings(withAdmin: true);
        settings["Database:InitializeOnStartup"] = flag;
        await using var services = Services(settings);

        await Initializer(services).StartAsync(CancellationToken.None);

        await using var scope = services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<LabFlowDbContext>().Database.CanConnectAsync());
    }

    [Fact]
    public async Task A_password_rejected_by_Identity_stops_the_startup_and_leaves_no_employee()
    {
        var settings = Settings(withAdmin: true);
        settings["Admin:Password"] = "weakpassword";
        await using var services = Services(settings);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Initializer(services).StartAsync(CancellationToken.None));

        Assert.StartsWith("Administratori nuk u krijua", error.Message);
        Assert.DoesNotContain("weakpassword", error.Message);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();
        Assert.Equal(0, await db.Set<Employee>().CountAsync());
        Assert.Equal(0, await db.Set<StaffUser>().CountAsync());
        Assert.DoesNotContain(_logs.Messages, m => m.Contains("weakpassword"));
    }

    [Fact]
    public async Task An_unreachable_database_stops_the_startup()
    {
        var settings = Settings(withAdmin: true);
        var unreachable = new NpgsqlConnectionStringBuilder(_connectionString) { Port = 1, Timeout = 2 }.ConnectionString;
        await using var services = Services(settings, unreachable);

        await Assert.ThrowsAnyAsync<Exception>(() => Initializer(services).StartAsync(CancellationToken.None));
    }

    [Fact]
    public void The_composition_root_registers_the_initializer_as_a_hosted_service()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:LabFlow"] = _fixture.ConnectionString,
                ["Jwt:Key"] = "test-only-signing-key-0123456789-abcdefghij"
            })
            .Build();
        using var provider = new ServiceCollection().AddLogging().AddLabFlow(configuration).BuildServiceProvider();

        Assert.Single(provider.GetServices<IHostedService>().OfType<DatabaseInitializer>());
    }

    private static Dictionary<string, string?> Settings(bool withAdmin)
    {
        var settings = new Dictionary<string, string?> { ["Database:InitializeOnStartup"] = "true" };
        if (withAdmin)
        {
            settings["Admin:Email"] = AdminEmail;
            settings["Admin:Password"] = AdminPassword;
        }

        return settings;
    }

    private ServiceProvider Services(Dictionary<string, string?> settings, string? connectionString = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging(b => b.AddProvider(_logs));
        services.AddSharedInfrastructure(connectionString ?? _connectionString);
        services.AddDatabaseInitialization(configuration);
        services.AddStaffAccounts(configuration);
        services.AddLabProcessingInfrastructure();
        return services.BuildServiceProvider();
    }

    private static DatabaseInitializer Initializer(IServiceProvider services) =>
        services.GetServices<IHostedService>().OfType<DatabaseInitializer>().Single();

    /// <summary>Every formatted log message and exception text, to check that the password never appears.</summary>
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
