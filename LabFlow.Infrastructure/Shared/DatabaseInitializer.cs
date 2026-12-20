using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.LabProcessing.Entities;
using LabFlow.Domain.LabProcessing.Enums;
using LabFlow.Infrastructure.Shared.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// At startup, when <c>Database:InitializeOnStartup</c> is true (default false): creates the database with
/// EnsureCreated (no migrations yet; the sequences are created with the schema) and seeds the first administrator
/// from <c>Admin:Email</c>, <c>Admin:Password</c>, <c>Admin:PersonalNumber</c> and <c>Admin:FullName</c> (DDD 0.7).
/// EnsureCreated never drops or changes anything: on an existing database it does nothing, so the schema changes
/// only with a new database (<c>docker compose down -v</c>). The seed is idempotent and runs in one transaction: it
/// never leaves an employee without an account or an account without an employee. Any failure (database not
/// reachable, password rejected by the Identity policy) stops the startup; the password is never logged.
/// Afterwards, only in the Development environment with <c>Database:SeedDemoData=true</c>, <see cref="DemoDataSeeder"/>
/// adds the demo data to a database that has no patient yet.
/// </summary>
public sealed class DatabaseInitializer : IHostedService
{
    public const string DefaultPersonalNumber = "ADMIN-0001";
    public const string DefaultFullName = "Administrator";

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseInitializer> _logger;
    private readonly IHostEnvironment? _environment;

    public DatabaseInitializer(
        IServiceScopeFactory scopes, IConfiguration configuration, ILogger<DatabaseInitializer> logger,
        IHostEnvironment? environment = null)
    {
        _scopes = scopes;
        _configuration = configuration;
        _logger = logger;
        _environment = environment;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_configuration.GetValue("Database:InitializeOnStartup", false))
        {
            return;
        }

        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabFlowDbContext>();

        // Creates the schema only if the database has none; never drops or alters existing tables.
        var created = await db.Database.EnsureCreatedAsync(cancellationToken);
        _logger.LogInformation(created ? "Databaza u krijua." : "Databaza ekziston; skema nuk ndryshohet.");

        var email = _configuration["Admin:Email"];
        var password = _configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            _logger.LogInformation("Administratori nuk u krijua: Admin:Email ose Admin:Password mungon");
        }
        else
        {
            var personalNumber = _configuration["Admin:PersonalNumber"] is { Length: > 0 } pn ? pn : DefaultPersonalNumber;
            var fullName = _configuration["Admin:FullName"] is { Length: > 0 } fn ? fn : DefaultFullName;

            await SeedAdministrator(scope.ServiceProvider, db, personalNumber, fullName, email);
        }

        await SeedDemoData(scope.ServiceProvider);
    }

    /// <summary>Development only, with Database:SeedDemoData=true; logs one line, and only when it created data.</summary>
    private async Task SeedDemoData(IServiceProvider services)
    {
        if (_environment?.IsDevelopment() != true || !_configuration.GetValue("Database:SeedDemoData", false))
        {
            return;
        }

        if (await services.GetRequiredService<DemoDataSeeder>().Seed())
        {
            _logger.LogInformation("Demo data created. Patient personal numbers: {First}, {Second}; staff password: {Password}",
                DemoDataSeeder.FirstPatientPersonalNumber, DemoDataSeeder.SecondPatientPersonalNumber, DemoDataSeeder.DemoPassword);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedAdministrator(
        IServiceProvider services, LabFlowDbContext db, string personalNumber, string fullName, string email)
    {
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var seeder = services.GetRequiredService<StaffAdministratorSeeder>();
        var accountCreated = false;
        var employeeCreated = false;

        try
        {
            await unitOfWork.InTransaction(async () =>
            {
                var normalized = personalNumber.Trim();
                var employee = await db.Set<Employee>().SingleOrDefaultAsync(e => e.PersonalNumber == normalized);
                if (employee is null)
                {
                    employee = Employee.Create(personalNumber, fullName, email, EmployeeRole.Administrator);
                    db.Add(employee);
                    await unitOfWork.SaveChanges(); // assigns the id the account refers to
                    employeeCreated = true;
                }

                accountCreated = await seeder.Seed(employee.Id);
            });
        }
        catch (ValidationException e)
        {
            // Identity rejected the account (e.g. the password policy). The message lists the broken rules, not the password.
            throw new InvalidOperationException(
                $"Administratori nuk u krijua: llogaria u refuzua nga Identity ({e.Message}). Kontrollo Admin:Password dhe Admin:Email.", e);
        }

        if (accountCreated)
        {
            _logger.LogInformation("Administratori {PersonalNumber} u krijua{Employee}.", personalNumber,
                employeeCreated ? "" : " (punonjësi ekzistonte)");
        }
        else
        {
            _logger.LogInformation("Administratori {PersonalNumber} ekziston; nuk u ndryshua.", personalNumber);
        }
    }
}
