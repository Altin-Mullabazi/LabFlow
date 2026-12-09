using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Infrastructure.Shared;
using LabFlow.Tests.Integration.Concurrency;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.Audit;

/// <summary>The change and its audit row are stored together, or neither (DDD 0.6), on a real PostgreSQL.</summary>
[Collection(PostgreSqlCollection.Name)]
public class AuditLogAtomicityTests
{
    private readonly PostgreSqlFixture _db;

    public AuditLogAtomicityTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task The_audit_row_is_saved_with_the_change()
    {
        var id = await Seed();
        var details = Guid.NewGuid().ToString();

        await using (var ctx = _db.NewContext())
        {
            var order = await ctx.Set<TestOrder>().SingleAsync(o => o.Id == id);
            order.Rename("renamed");
            new AuditLog(ctx, new UtcClock()).Record("Order.Rename", nameof(TestOrder), id, details);
            await UnitOfWork(ctx).SaveChanges();
        }

        await using var check = _db.NewContext();
        Assert.Equal("renamed", (await check.Set<TestOrder>().SingleAsync(o => o.Id == id)).Name);
        var entry = await check.Set<AuditEntry>().SingleAsync(e => e.Details == details);
        Assert.Equal(id, entry.EntityId);
    }

    [Fact]
    public async Task When_the_save_fails_neither_the_change_nor_the_audit_row_is_stored()
    {
        var id = await Seed();
        var details = Guid.NewGuid().ToString();
        await using var winner = _db.NewContext();
        await using var loser = _db.NewContext();
        var orderW = await winner.Set<TestOrder>().SingleAsync(o => o.Id == id);
        var orderL = await loser.Set<TestOrder>().SingleAsync(o => o.Id == id);

        orderW.Rename("by winner");
        await UnitOfWork(winner).SaveChanges();

        orderL.Rename("by loser");
        new AuditLog(loser, new UtcClock()).Record("Order.Rename", nameof(TestOrder), id, details);
        await Assert.ThrowsAsync<ConcurrencyException>(() => UnitOfWork(loser).SaveChanges());

        await using var check = _db.NewContext();
        Assert.Equal("by winner", (await check.Set<TestOrder>().SingleAsync(o => o.Id == id)).Name);
        Assert.False(await check.Set<AuditEntry>().AnyAsync(e => e.Details == details));
    }

    private async Task<int> Seed()
    {
        await using var ctx = _db.NewContext();
        var order = new TestOrder("audit-" + Guid.NewGuid().ToString("N")[..12], "seed");
        ctx.Add(order);
        await UnitOfWork(ctx).SaveChanges();
        return order.Id;
    }

    private sealed class UtcClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
