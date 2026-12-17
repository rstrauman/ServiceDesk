using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.SharedKernel.Persistence;

/// <summary>Reads every <see cref="DateTime"/> back as <see cref="DateTimeKind.Utc"/> (DATABASE §1: always UTC).</summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v,
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

/// <summary>Stores a strongly-typed ID as its primitive value.</summary>
public sealed class StronglyTypedIdConverter<TId, TValue>() : ValueConverter<TId, TValue>(
    id => id.Value,
    value => Create(value))
    where TId : struct, IStronglyTypedId<TId, TValue>
    where TValue : notnull
{
    // Expression trees can't call a static abstract member directly.
    private static TId Create(TValue value) => TId.From(value);
}

/// <summary>The DATABASE §1 column conventions shared by every module DbContext.</summary>
public static class ModelConventions
{
    /// <summary>Enum columns are <c>varchar(30)</c> (DATABASE §1).</summary>
    public const int EnumMaxLength = 30;

    /// <summary>
    /// Every <see cref="DateTime"/> and <see cref="DateTime"/>? property becomes <c>datetime2(3)</c> and is read back
    /// as UTC. <see cref="ModuleDbContext"/> applies this; call it yourself only from a context that isn't one.
    /// </summary>
    public static ModelConfigurationBuilder ApplyModuleConventions(this ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("datetime2(3)");
        return configurationBuilder;
    }

    /// <summary>Maps every property of type <typeparamref name="TId"/> to its primitive value. Call from <c>ConfigureConventions</c>.</summary>
    public static ModelConfigurationBuilder AddStronglyTypedId<TId, TValue>(this ModelConfigurationBuilder configurationBuilder)
        where TId : struct, IStronglyTypedId<TId, TValue>
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TId>().HaveConversion<StronglyTypedIdConverter<TId, TValue>>();
        return configurationBuilder;
    }

    /// <summary>
    /// Stores an enum property as a <c>varchar(30)</c> string with a <c>CK_&lt;Table&gt;_&lt;Property&gt;</c> CHECK
    /// constraint listing the allowed names (DATABASE §1). Call after <c>ToTable</c>. Adding an enum member
    /// changes the constraint, so it needs a migration (the pending-model-changes check catches a missing one).
    /// </summary>
    public static EntityTypeBuilder<TEntity> HasStringEnum<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> entity,
        Expression<Func<TEntity, TEnum>> property)
        where TEntity : class
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(property);

        var names = Enum.GetNames<TEnum>();
        if (names.Any(n => n.Length > EnumMaxLength))
        {
            throw new InvalidOperationException($"{typeof(TEnum).Name} has a member longer than {EnumMaxLength} characters.");
        }

        var column = entity.Property(property).HasConversion<string>().HasMaxLength(EnumMaxLength).IsUnicode(false).Metadata.GetColumnName();
        var table = entity.Metadata.GetTableName()
            ?? throw new InvalidOperationException($"Map {typeof(TEntity).Name} to a table (ToTable) before HasStringEnum.");
        var allowed = string.Join(", ", names.Select(n => $"'{n}'"));
        entity.ToTable(t => t.HasCheckConstraint($"CK_{table}_{column}", $"[{column}] IN ({allowed})"));
        return entity;
    }
}
