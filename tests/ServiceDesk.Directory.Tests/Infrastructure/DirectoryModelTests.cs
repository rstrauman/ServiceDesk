using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.Directory.Domain;
using ServiceDesk.Directory.Infrastructure;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Directory.Tests.Infrastructure;

/// <summary>The EF model behind the <c>directory</c> schema (DATABASE §1, §3). No database needed.</summary>
public sealed class DirectoryModelTests
{
    // The design-time model keeps everything configured (provider types, CHECK constraints).
    private static readonly IModel _model = CreateContext().GetService<IDesignTimeModel>().Model;
    private static readonly IModel _runtimeModel = CreateContext().Model;

    [Fact]
    public void Every_table_is_in_the_directory_schema() =>
        Assert.All(_model.GetEntityTypes(), e => Assert.Equal("directory", e.GetSchema()));

    [Fact]
    public void Team_RowVersion_is_the_optimistic_concurrency_token()
    {
        var rowVersion = _model.FindEntityType(typeof(Team))!.FindProperty(nameof(Team.RowVersion))!;

        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
        Assert.Equal("rowversion", rowVersion.GetColumnType());
    }

    [Fact]
    public void Every_DateTime_is_datetime2_3_and_read_back_as_UTC()
    {
        var dates = _model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.ClrType == typeof(DateTime)).ToList();

        Assert.Equal(3, dates.Count);
        Assert.All(dates, p => Assert.Equal("datetime2(3)", p.GetColumnType()));
        Assert.All(dates, p => Assert.IsType<UtcDateTimeConverter>(p.GetValueConverter()));
    }

    [Fact]
    public void Ids_are_strongly_typed_and_stored_as_their_primitive_values()
    {
        Assert.Equal(typeof(int), StoredAs<Team>(nameof(Team.Id)));
        Assert.Equal(ValueGenerated.OnAdd, Property<Team>(nameof(Team.Id)).ValueGenerated);
        Assert.Equal(typeof(int), StoredAs<Organization>(nameof(Organization.Id)));
        Assert.Equal(typeof(int), StoredAs<TeamMembership>(nameof(TeamMembership.TeamId)));
        Assert.Equal(typeof(Guid), StoredAs<TeamMembership>(nameof(TeamMembership.UserId)));
        Assert.Equal(typeof(TeamId), Property<TeamMembership>(nameof(TeamMembership.TeamId)).ClrType);
        Assert.Equal(typeof(UserId), Property<TeamMembership>(nameof(TeamMembership.UserId)).ClrType);
    }

    [Fact]
    public void Organization_Type_is_a_varchar_30_string_with_a_CHECK_of_the_enum_names()
    {
        var type = Property<Organization>(nameof(Organization.Type));

        Assert.Equal(typeof(string), type.GetProviderClrType());
        Assert.Equal(30, type.GetMaxLength());
        Assert.False(type.IsUnicode());
        var check = Assert.Single(_model.FindEntityType(typeof(Organization))!.GetCheckConstraints());
        Assert.Equal("CK_Organizations_Type", check.Name);
        Assert.Equal("[Type] IN ('Internal', 'External')", check.Sql);
    }

    [Fact]
    public void Membership_has_a_foreign_key_to_Teams_only_and_never_cascades()
    {
        var foreignKey = Assert.Single(_model.FindEntityType(typeof(TeamMembership))!.GetForeignKeys());

        Assert.Equal(typeof(Team), foreignKey.PrincipalEntityType.ClrType);
        Assert.Equal([nameof(TeamMembership.TeamId)], foreignKey.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.NoAction, foreignKey.DeleteBehavior);
    }

    private static IProperty Property<T>(string name) => _model.FindEntityType(typeof(T))!.FindProperty(name)!;

    /// <summary>The provider type, from the runtime model's type mapping (conventions put the converter there).</summary>
    private static Type? StoredAs<T>(string name) =>
        _runtimeModel.FindEntityType(typeof(T))!.FindProperty(name)!.GetTypeMapping().Converter?.ProviderClrType;

    private static DirectoryDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<DirectoryDbContext>().UseSqlServer(sql => sql.UseCompatibilityLevel(170)).Options);
}
