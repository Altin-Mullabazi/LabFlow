using LabFlow.Infrastructure.LabProcessing;
using LabFlow.Infrastructure.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace LabFlow.Tests.Integration.Shared;

/// <summary>
/// The production migrations (LabFlow.Infrastructure/Shared/Migrations) with the production <see cref="LabFlowDbContext"/>
/// on PostgreSQL (DDD 0.8.1). Each test uses a database of its own on the shared container, which does not exist yet.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class MigrationTests
{
    private readonly string _connectionString;

    public MigrationTests(PostgreSqlFixture fixture)
    {
        _connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = "mig_" + Guid.NewGuid().ToString("N")[..12]
        }.ConnectionString;
    }

    [Fact]
    public async Task Migrate_creates_an_empty_database_and_applies_every_migration()
    {
        await using var db = Context();

        await db.Database.MigrateAsync();

        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains("20", db.Database.GetMigrations().Single(m => m.EndsWith("_InitialCreate")));
    }

    [Fact]
    public void The_model_snapshot_matches_the_model_so_no_migration_is_missing()
    {
        using var db = Context();

        // Fails when an entity or configuration changed without `dotnet ef migrations add`.
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task The_filtered_unique_indexes_and_the_cross_module_foreign_keys_exist()
    {
        await using (var db = Context())
        {
            await db.Database.MigrateAsync();
        }

        var indexes = await Rows("SELECT indexname, indexdef FROM pg_indexes WHERE schemaname = 'public'");
        var processIndex = indexes.Single(i => i[0] == "ix_analysis_process_requested_analysis_id")[1];
        Assert.Contains("UNIQUE", processIndex);
        Assert.Contains("WHERE (is_open = true)", processIndex);
        var reportIndex = indexes.Single(i => i[0] == "ix_report_request_id")[1];
        Assert.Contains("UNIQUE", reportIndex);
        Assert.Contains("WHERE ((status)::text = 'Issued'::text)", reportIndex);

        var foreignKeys = (await Rows("SELECT conname, confdeltype::text FROM pg_constraint WHERE contype = 'f'"))
            .ToDictionary(r => r[0], r => r[1]);
        foreach (var name in new[]
                 {
                     "fk_sample_patient_patient_id",
                     "fk_analysis_process_requested_analysis_requested_analysis_id",
                     "fk_report_results_result_result_id",
                     "fk_staff_users_employee_employee_id"
                 })
        {
            Assert.True(foreignKeys.TryGetValue(name, out var onDelete), $"Missing foreign key {name}.");
            Assert.Equal("r", onDelete); // RESTRICT
        }
    }

    [Fact]
    public async Task The_sequences_exist()
    {
        await using (var db = Context())
        {
            await db.Database.MigrateAsync();
        }

        var sequences = (await Rows("SELECT sequencename FROM pg_sequences WHERE schemaname = 'public'")).Select(r => r[0]);

        Assert.Contains(LabFlowDbContext.SampleBarcodeSequence, sequences);
        Assert.Contains(LabFlowDbContext.ReportNumberSequence, sequences);
    }

    [Fact]
    public async Task A_database_created_before_the_migrations_stops_the_startup_and_is_not_changed()
    {
        await using (var db = Context())
        {
            await db.Database.EnsureCreatedAsync(); // the old way (Phase A), in this test only
        }

        var tablesBefore = await TableNames();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:InitializeOnStartup"] = "true",
                ["Admin:Email"] = "admin@labflow.test",
                ["Admin:Password"] = "Admin-Pass-123!"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddSharedInfrastructure(_connectionString);
        services.AddDatabaseInitialization(configuration);
        services.AddStaffAccounts(configuration);
        services.AddLabProcessingInfrastructure();
        await using var provider = services.BuildServiceProvider();
        var initializer = provider.GetServices<IHostedService>().OfType<DatabaseInitializer>().Single();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => initializer.StartAsync(CancellationToken.None));

        Assert.Equal("Databaza është krijuar para migrimeve. Bëj `docker compose down -v` dhe nise përsëri.", error.Message);
        Assert.Equal(DatabaseInitializer.CreatedBeforeMigrationsMessage, error.Message);
        var tablesAfter = await TableNames();
        Assert.Equal(tablesBefore, tablesAfter);
        Assert.DoesNotContain("__EFMigrationsHistory", tablesAfter);
        Assert.Equal("0", (await Rows("SELECT count(*)::text FROM employee"))[0][0]);
    }

    private LabFlowDbContext Context() =>
        new(new DbContextOptionsBuilder<LabFlowDbContext>().UseNpgsql(_connectionString).Options);

    private async Task<List<string>> TableNames() =>
        (await Rows("""
            SELECT table_name FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY table_name
            """)).Select(r => r[0]).ToList();

    private async Task<List<string[]>> Rows(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string[]>();
        while (await reader.ReadAsync())
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < row.Length; i++) row[i] = reader.GetString(i);
            rows.Add(row);
        }

        return rows;
    }
}
