using System.Reflection;
using LabFlow.Domain.Shared;
using LabFlow.Infrastructure.Shared.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// The single <see cref="DbContext"/> of the system. It has no <c>DbSet</c> for module entities:
/// repositories use <c>Set&lt;T&gt;()</c>, and each module brings its own
/// <see cref="IEntityTypeConfiguration{TEntity}"/> classes, loaded with <c>ApplyConfigurationsFromAssembly</c>.
/// Conventions for the whole model: snake_case names, enums stored as text, and
/// <see cref="AggregateRoot.Version"/> as the optimistic concurrency token of every aggregate root.
/// It also holds the Identity tables of staff accounts (<see cref="StaffUser"/>), named in snake_case.
/// </summary>
public class LabFlowDbContext : IdentityUserContext<StaffUser, int>
{
    public LabFlowDbContext(DbContextOptions<LabFlowDbContext> options) : base(options) { }

    /// <summary>For derived contexts (e.g. tests) that pass their own options type.</summary>
    protected LabFlowDbContext(DbContextOptions options) : base(options) { }

    /// <summary>PostgreSQL sequence that numbers sample barcodes.</summary>
    public const string SampleBarcodeSequence = "sample_barcode_seq";

    /// <summary>PostgreSQL sequence that numbers reports.</summary>
    public const string ReportNumberSequence = "report_number_seq";

    /// <summary>Assemblies whose entity configurations are applied. Tests add their own.</summary>
    protected virtual IEnumerable<Assembly> ConfigurationAssemblies => [typeof(LabFlowDbContext).Assembly];

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSnakeCaseNamingConvention();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Statuses (enums) are stored as text, not as numbers.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity tables for staff accounts (no role tables: the role comes from Employee.Role).
        base.OnModelCreating(modelBuilder);

        foreach (var assembly in ConfigurationAssemblies.Distinct())
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }

        // Foreign keys between Lab Processing and Patient Portal (after both modules' configurations).
        CrossModuleForeignKeys.Configure(modelBuilder);

        // Numbers of sample barcodes (Lab Processing BarcodeGenerator); it never restarts.
        modelBuilder.HasSequence<long>(SampleBarcodeSequence);

        // Numbers of reports (Patient Portal ReportNumberGenerator); it never restarts.
        modelBuilder.HasSequence<long>(ReportNumberSequence);

        ConfigureAggregateRoots(modelBuilder);
    }

    private static void ConfigureAggregateRoots(ModelBuilder modelBuilder)
    {
        var roots = modelBuilder.Model.GetEntityTypes()
            .Where(t => t.BaseType is null && typeof(AggregateRoot).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();

        foreach (var clrType in roots)
        {
            var entity = modelBuilder.Entity(clrType);
            entity.Property(nameof(AggregateRoot.Version)).IsConcurrencyToken();
            entity.Ignore(nameof(AggregateRoot.TouchRequested));
            entity.Ignore(nameof(AggregateRoot.DomainEvents));
        }
    }
}
