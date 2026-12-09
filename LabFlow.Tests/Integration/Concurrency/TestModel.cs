using System.Reflection;
using LabFlow.Domain.Shared;
using LabFlow.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Tests.Integration.Concurrency;

// Test-only aggregate: modules (M1, M2) do not exist yet, so the shared persistence is tested on these types.

public enum TestLineStatus
{
    Active,
    Closed
}

public class TestOrder : AggregateRoot
{
    private readonly List<TestLine> _lines = new();

    private TestOrder() { }

    public TestOrder(string code, string name)
    {
        Code = code;
        Name = name;
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public IReadOnlyCollection<TestLine> Lines => _lines.AsReadOnly();

    public void Rename(string name) => Name = name;

    public TestLine AddLine(string description, TestLineStatus status = TestLineStatus.Closed)
    {
        var line = new TestLine(description, status);
        _lines.Add(line);
        return line;
    }
}

public class TestLine
{
    private TestLine() { }

    public TestLine(string description, TestLineStatus status)
    {
        Description = description;
        Status = status;
    }

    /// <summary>Used only to create a line with an invalid foreign key.</summary>
    public static TestLine ForOrder(int orderId, string description) =>
        new(description, TestLineStatus.Closed) { OrderId = orderId };

    public int Id { get; private set; }

    public int OrderId { get; private set; }

    public string Description { get; private set; } = null!;

    public TestLineStatus Status { get; private set; }

    public void Describe(string description) => Description = description;
}

public class TestOrderConfiguration : IEntityTypeConfiguration<TestOrder>
{
    public void Configure(EntityTypeBuilder<TestOrder> b)
    {
        b.ToTable("test_orders");
        b.HasKey(o => o.Id);
        b.Property(o => o.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(o => o.Code).IsUnique();
        b.Property(o => o.Name).HasMaxLength(200).IsRequired();
        b.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class TestLineConfiguration : IEntityTypeConfiguration<TestLine>
{
    public void Configure(EntityTypeBuilder<TestLine> b)
    {
        b.ToTable("test_lines");
        b.HasKey(l => l.Id);
        b.Property(l => l.Description).HasMaxLength(200).IsRequired();
        b.Property(l => l.Status).HasMaxLength(20);
        // At most one Active line per order (filtered unique index).
        b.HasIndex(l => l.OrderId).IsUnique().HasFilter("status = 'Active'");
        b.HasAggregateRoot<TestLine, TestOrder>(l => l.OrderId);
    }
}

/// <summary>The production context plus the configurations of this test assembly.</summary>
public class TestDbContext : LabFlowDbContext
{
    public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }

    protected override IEnumerable<Assembly> ConfigurationAssemblies =>
        base.ConfigurationAssemblies.Append(typeof(TestDbContext).Assembly);
}
