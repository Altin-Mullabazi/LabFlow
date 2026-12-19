using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace LabFlow.Tests.Integration.Concurrency;

/// <summary>
/// One PostgreSQL container for all concurrency tests. The schema is created with EnsureCreated
/// (Phase A: no migrations). Tests use unique codes, so they do not depend on each other.
/// </summary>
public class PostgreSqlFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>For hosts that build their own DbContext (e.g. the API with the real composition root).</summary>
    public string ConnectionString => _container.GetConnectionString();

    public TestDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(_container.GetConnectionString())
            .Options);

    public static EfUnitOfWork UnitOfWork(TestDbContext db) => new(db);
}

[CollectionDefinition(Name)]
public class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL";
}
