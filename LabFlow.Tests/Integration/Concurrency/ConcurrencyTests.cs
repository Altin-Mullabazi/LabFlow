using LabFlow.Application.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static LabFlow.Tests.Integration.Concurrency.PostgreSqlFixture;

namespace LabFlow.Tests.Integration.Concurrency;

/// <summary>
/// Optimistic concurrency of the shared persistence (DDD 0.5.1) on a real PostgreSQL:
/// Version bump per aggregate, Touch(), and translation of unique / foreign key violations.
/// Concurrency is made deterministic by loading both contexts before either one saves.
/// </summary>
[Collection(PostgreSqlCollection.Name)]
public class ConcurrencyTests
{
    private readonly PostgreSqlFixture _db;

    public ConcurrencyTests(PostgreSqlFixture db)
    {
        _db = db;
    }

    [Fact]
    public async Task Two_parallel_changes_of_the_same_aggregate_one_saves_the_other_gets_ConcurrencyException()
    {
        var id = await Seed();
        await using var a = _db.NewContext();
        await using var b = _db.NewContext();
        var orderA = await a.Set<TestOrder>().SingleAsync(o => o.Id == id);
        var orderB = await b.Set<TestOrder>().SingleAsync(o => o.Id == id);

        orderA.Rename("by A");
        orderB.Rename("by B");
        var results = await Task.WhenAll(
            Capture(() => UnitOfWork(a).SaveChanges()),
            Capture(() => UnitOfWork(b).SaveChanges()));

        Assert.Single(results, r => r is null);
        Assert.Single(results, r => r is ConcurrencyException);
        Assert.Equal(1, (await Load(id)).Version);
    }

    [Fact]
    public async Task Changing_only_a_child_increments_the_root_version_once()
    {
        var id = await Seed(withLine: true);
        await using var ctx = _db.NewContext();
        var order = await ctx.Set<TestOrder>().Include(o => o.Lines).SingleAsync(o => o.Id == id);

        order.Lines.Single().Describe("changed");
        order.AddLine("second");
        order.AddLine("third");
        await UnitOfWork(ctx).SaveChanges();

        var saved = await Load(id);
        Assert.Equal(1, saved.Version); // one bump per root, however many children changed
        Assert.Equal("seed", saved.Name);
        Assert.Equal(3, saved.Lines.Count);
    }

    [Fact]
    public async Task Touch_only_increments_the_version_without_changing_data()
    {
        var id = await Seed();
        await using var ctx = _db.NewContext();
        var order = await ctx.Set<TestOrder>().SingleAsync(o => o.Id == id);

        order.Touch();
        await UnitOfWork(ctx).SaveChanges();

        Assert.False(order.TouchRequested);
        var saved = await Load(id);
        Assert.Equal(1, saved.Version);
        Assert.Equal("seed", saved.Name);
    }

    [Fact]
    public async Task Two_inserts_with_the_same_unique_code_the_second_gets_ConflictException()
    {
        var code = NewCode();
        await using var a = _db.NewContext();
        await using var b = _db.NewContext();
        a.Add(new TestOrder(code, "A"));
        b.Add(new TestOrder(code, "B"));

        var results = await Task.WhenAll(
            Capture(() => UnitOfWork(a).SaveChanges()),
            Capture(() => UnitOfWork(b).SaveChanges()));

        Assert.Single(results, r => r is null);
        Assert.Single(results, r => r is ConflictException);
    }

    [Fact]
    public async Task Touch_in_parallel_with_a_change_of_the_same_aggregate_one_gets_ConcurrencyException()
    {
        var id = await Seed();
        await using var a = _db.NewContext();
        await using var b = _db.NewContext();
        var orderA = await a.Set<TestOrder>().SingleAsync(o => o.Id == id);
        var orderB = await b.Set<TestOrder>().SingleAsync(o => o.Id == id);

        orderA.Touch();
        orderB.Rename("by B");
        await UnitOfWork(a).SaveChanges();

        await Assert.ThrowsAsync<ConcurrencyException>(() => UnitOfWork(b).SaveChanges());
        var saved = await Load(id);
        Assert.Equal(1, saved.Version);
        Assert.Equal("seed", saved.Name);
    }

    [Fact]
    public async Task A_second_Active_line_for_the_same_order_gets_ConflictException()
    {
        var id = await Seed();
        await using (var first = _db.NewContext())
        {
            var order = await first.Set<TestOrder>().SingleAsync(o => o.Id == id);
            order.AddLine("active 1", TestLineStatus.Active);
            order.AddLine("closed 1", TestLineStatus.Closed);
            await UnitOfWork(first).SaveChanges();
        }

        await using var second = _db.NewContext();
        var again = await second.Set<TestOrder>().SingleAsync(o => o.Id == id);
        again.AddLine("active 2", TestLineStatus.Active);

        await Assert.ThrowsAsync<ConflictException>(() => UnitOfWork(second).SaveChanges());
        var saved = await Load(id);
        Assert.Single(saved.Lines, l => l.Status == TestLineStatus.Active);
        Assert.Equal(1, saved.Version);
    }

    [Fact]
    public async Task A_child_with_an_invalid_foreign_key_gets_ConflictException()
    {
        await using var ctx = _db.NewContext();
        ctx.Add(TestLine.ForOrder(int.MaxValue, "orphan"));

        await Assert.ThrowsAsync<ConflictException>(() => UnitOfWork(ctx).SaveChanges());
    }

    [Fact]
    public async Task A_new_root_is_saved_with_version_0_and_a_change_makes_it_1()
    {
        await using var ctx = _db.NewContext();
        var order = new TestOrder(NewCode(), "new");
        ctx.Add(order);
        await UnitOfWork(ctx).SaveChanges();
        Assert.Equal(0, (await Load(order.Id)).Version);

        order.Rename("renamed");
        await UnitOfWork(ctx).SaveChanges();

        var saved = await Load(order.Id);
        Assert.Equal(1, saved.Version);
        Assert.Equal(1, order.Version);
        Assert.Equal("renamed", saved.Name);
    }

    private async Task<int> Seed(bool withLine = false)
    {
        await using var ctx = _db.NewContext();
        var order = new TestOrder(NewCode(), "seed");
        if (withLine)
        {
            order.AddLine("line 1");
        }
        ctx.Add(order);
        await UnitOfWork(ctx).SaveChanges();
        return order.Id;
    }

    private async Task<TestOrder> Load(int id)
    {
        await using var ctx = _db.NewContext();
        return await ctx.Set<TestOrder>().AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id);
    }

    private static string NewCode() => "T-" + Guid.NewGuid().ToString("N")[..12];

    private static async Task<Exception?> Capture(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
