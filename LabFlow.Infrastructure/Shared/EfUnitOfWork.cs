using LabFlow.Application.Shared;
using LabFlow.Application.Shared.Exceptions;
using LabFlow.Domain.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Saves one operation (DDD 0.5.1). Before saving, increments <see cref="AggregateRoot.Version"/> once for every
/// tracked root that changed, whose children changed, or that requested <see cref="AggregateRoot.Touch"/>; the
/// UPDATE then runs as <c>... SET version = v + 1 WHERE id = ? AND version = v</c>. EF Core and Npgsql
/// exceptions are translated to Application exceptions. Domain events are not published here.
/// </summary>
public class EfUnitOfWork : IUnitOfWork
{
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";

    private readonly LabFlowDbContext _db;

    public EfUnitOfWork(LabFlowDbContext db)
    {
        _db = db;
    }

    public async Task SaveChanges()
    {
        _db.ChangeTracker.DetectChanges();

        var bumped = await BumpVersions();

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            Revert(bumped);
            throw new ConcurrencyException("The data was changed by someone else. Reload it and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg)
        {
            Revert(bumped);
            throw new ConflictException($"A record with the same unique value already exists ({pg.ConstraintName}).");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: ForeignKeyViolation } pg)
        {
            Revert(bumped);
            throw new ConflictException($"The operation refers to a record that does not exist or is still in use ({pg.ConstraintName}).");
        }

        foreach (var root in _db.ChangeTracker.Entries<AggregateRoot>())
        {
            root.Entity.AcknowledgeSaved();
        }
    }

    public async Task InTransaction(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_db.Database.CurrentTransaction is not null)
        {
            // Already inside a transaction: the outer call commits or rolls back.
            await action();
            return;
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            await action();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>Increments Version once per changed root and marks it modified. Returns the bumped roots.</summary>
    private async Task<List<EntityEntry>> BumpVersions()
    {
        var entries = _db.ChangeTracker.Entries().ToList();
        var toBump = new HashSet<EntityEntry>(ReferenceEqualityComparer.Instance);

        foreach (var entry in entries)
        {
            if (entry.Entity is AggregateRoot root)
            {
                if (entry.State == EntityState.Modified || (entry.State == EntityState.Unchanged && root.TouchRequested))
                {
                    toBump.Add(entry);
                }
                continue;
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            foreach (var rootEntry in await FindRootsOf(entry))
            {
                if (rootEntry.State is EntityState.Unchanged or EntityState.Modified)
                {
                    toBump.Add(rootEntry);
                }
            }
        }

        var bumped = new List<EntityEntry>();
        foreach (var entry in toBump)
        {
            var version = entry.Property(nameof(AggregateRoot.Version));
            version.CurrentValue = (int)version.OriginalValue! + 1;
            version.IsModified = true; // the UPDATE runs even if no other column of the root changed
            bumped.Add(entry);
        }

        return bumped;
    }

    /// <summary>The tracked (or loaded) root entries a changed child belongs to, by the child → root map.</summary>
    private async Task<List<EntityEntry>> FindRootsOf(EntityEntry child)
    {
        var mapping = FindMapping(child);
        if (mapping is null)
        {
            return [];
        }

        var (rootType, foreignKey) = mapping.Value;
        var fk = child.Property(foreignKey);

        var ids = new HashSet<int>();
        if (fk.CurrentValue is int current) ids.Add(current);
        if (child.State != EntityState.Added && fk.OriginalValue is int original) ids.Add(original);

        var result = new List<EntityEntry>();
        foreach (var id in ids)
        {
            var tracked = _db.ChangeTracker.Entries()
                .FirstOrDefault(e => rootType.IsInstanceOfType(e.Entity) && ((AggregateRoot)e.Entity).Id == id);

            if (tracked is not null)
            {
                result.Add(tracked);
                continue;
            }

            // Child changed without its root loaded: load the root so its Version is checked too.
            var loaded = await _db.FindAsync(rootType, id);
            if (loaded is not null)
            {
                result.Add(_db.Entry(loaded));
            }
        }

        return result;
    }

    private static (Type RootType, string ForeignKey)? FindMapping(EntityEntry child)
    {
        for (var type = child.Metadata; type is not null; type = type.BaseType)
        {
            var mapping = AggregateRootMapping.FindAggregateRoot(type);
            if (mapping is not null)
            {
                return mapping;
            }
        }

        return null;
    }

    private static void Revert(List<EntityEntry> bumped)
    {
        foreach (var entry in bumped)
        {
            var version = entry.Property(nameof(AggregateRoot.Version));
            version.CurrentValue = version.OriginalValue;
        }
    }
}
