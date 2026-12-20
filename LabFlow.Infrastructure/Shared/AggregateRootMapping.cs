using System.Linq.Expressions;
using LabFlow.Domain.Shared;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabFlow.Infrastructure.Shared;

/// <summary>
/// Child → root map. A child entity of an aggregate declares, in its EF configuration, which root it
/// belongs to and through which foreign key. <see cref="EfUnitOfWork"/> uses it to bump the root's
/// <see cref="AggregateRoot.Version"/> when only a child changed. The map is stored as model annotations,
/// so the domain knows nothing about it. The root type is stored by name (full name and assembly, without version),
/// not as a <see cref="Type"/>, so the migrations model snapshot can hold it as plain text.
/// </summary>
public static class AggregateRootMapping
{
    internal const string RootTypeAnnotation = "LabFlow:AggregateRootType";
    internal const string ForeignKeyAnnotation = "LabFlow:AggregateRootForeignKey";

    public static EntityTypeBuilder<TChild> HasAggregateRoot<TChild, TRoot>(
        this EntityTypeBuilder<TChild> builder,
        Expression<Func<TChild, int>> foreignKey)
        where TChild : class
        where TRoot : AggregateRoot
    {
        if (foreignKey.Body is not MemberExpression { Member.Name: var propertyName })
        {
            throw new ArgumentException("The foreign key must be a simple property access, e.g. x => x.OrderId.", nameof(foreignKey));
        }

        builder.HasAnnotation(RootTypeAnnotation, $"{typeof(TRoot).FullName}, {typeof(TRoot).Assembly.GetName().Name}");
        builder.HasAnnotation(ForeignKeyAnnotation, propertyName);
        return builder;
    }

    /// <summary>The root type and foreign key property of a child entity, or null if it is not mapped as a child.</summary>
    internal static (Type RootType, string ForeignKey)? FindAggregateRoot(IReadOnlyEntityType entityType)
    {
        var rootType = entityType.FindAnnotation(RootTypeAnnotation)?.Value is string name
            ? Type.GetType(name, throwOnError: true)
            : null;
        var foreignKey = entityType.FindAnnotation(ForeignKeyAnnotation)?.Value as string;
        return rootType is null || foreignKey is null ? null : (rootType, foreignKey);
    }
}
