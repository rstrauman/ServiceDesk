using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.ValueGeneration;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Identity.Tests.Infrastructure;

/// <summary>The EF model behind the <c>identity</c> schema (DATABASE §1, §2). No database needed.</summary>
public sealed class IdentityModelTests
{
    // The design-time model keeps everything configured (provider types, CHECK constraints).
    private static readonly IModel _model = TestContexts.Create().GetService<IDesignTimeModel>().Model;

    [Fact]
    public void Every_table_is_in_the_identity_schema_under_its_DATABASE_2_name()
    {
        Assert.All(_model.GetEntityTypes(), e => Assert.Equal("identity", e.GetSchema()));
        Assert.Equal(
            ["AuthAuditLog", "DataProtectionKeys", "Invitations", "RoleClaims", "Roles", "Sessions", "UserClaims", "UserLogins", "UserRoles", "UserTokens", "Users"],
            _model.GetEntityTypes().Select(e => e.GetTableName()!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(typeof(User))]
    [InlineData(typeof(IdentityRole<Guid>))]
    public void Guid_keys_are_generated_by_EF_as_sequential_GUIDs(Type entity)
    {
        using var db = TestContexts.Create();
        var key = db.Model.FindEntityType(entity)!.FindPrimaryKey()!.Properties.Single();

        Assert.Equal(typeof(Guid), key.ClrType);
        Assert.Equal(ValueGenerated.OnAdd, key.ValueGenerated);
        Assert.True(db.GetService<IValueGeneratorSelector>().TrySelect(key, key.DeclaringType, out var generator));
        Assert.IsType<SequentialGuidValueGenerator>(generator);
    }

    [Fact]
    public void Every_DateTime_is_datetime2_3_and_read_back_as_UTC()
    {
        var dates = _model.GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)).ToList();

        Assert.Equal(11, dates.Count); // Users 3, Invitations 4, AuthAuditLog 1, Sessions 3.
        Assert.All(dates, p => Assert.Equal("datetime2(3)", p.GetColumnType()));
        Assert.All(dates, p => Assert.IsType<UtcDateTimeConverter>(p.GetValueConverter()));
    }

    [Fact]
    public void Users_have_the_profile_columns_and_both_CHECKs()
    {
        var users = _model.FindEntityType(typeof(User))!;

        Assert.Equal(100, users.FindProperty(nameof(User.DisplayName))!.GetMaxLength());
        Assert.False(users.FindProperty(nameof(User.DisplayName))!.IsNullable);
        Assert.True(users.FindProperty(nameof(User.OrganizationId))!.IsNullable);
        Assert.Equal(
            [("CK_Users_Kind", "[Kind] IN ('Requester', 'Staff')"), ("CK_Users_StaffHasNoOrganization", "[Kind] <> 'Staff' OR [OrganizationId] IS NULL")],
            users.GetCheckConstraints().Select(c => (c.Name!, c.Sql)).Order());
    }

    [Fact]
    public void Users_NormalizedEmail_and_NormalizedUserName_are_unique()
    {
        var users = _model.FindEntityType(typeof(User))!;

        Assert.True(users.GetIndexes().Single(i => i.Properties.Single().Name == nameof(User.NormalizedEmail)).IsUnique);
        Assert.True(users.GetIndexes().Single(i => i.Properties.Single().Name == nameof(User.NormalizedUserName)).IsUnique);
    }

    // D-021: OrganizationId points into another module, so no foreign key; the only principal is Users or Roles.
    [Fact]
    public void Foreign_keys_stay_inside_the_module()
    {
        var foreignKeys = _model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()).ToList();

        Assert.All(foreignKeys, fk => Assert.Contains(fk.PrincipalEntityType.ClrType, new[] { typeof(User), typeof(IdentityRole<Guid>) }));
        Assert.DoesNotContain(foreignKeys, fk => fk.Properties.Any(p => p.Name == nameof(User.OrganizationId)));
    }

    [Fact]
    public void Invitation_TokenHash_is_a_unique_binary_32_and_pending_invitations_are_indexed_by_email()
    {
        var invitations = _model.FindEntityType(typeof(Invitation))!;
        var tokenHash = invitations.FindProperty(nameof(Invitation.TokenHash))!;

        Assert.Equal("binary(32)", tokenHash.GetColumnType());
        Assert.True(invitations.GetIndexes().Single(i => i.Properties.Single() == tokenHash).IsUnique);
        var byEmail = invitations.GetIndexes().Single(i => i.Properties.Single().Name == nameof(Invitation.Email));
        Assert.False(byEmail.IsUnique);
        Assert.Equal("[AcceptedAt] IS NULL AND [RevokedAt] IS NULL", byEmail.GetFilter());
        Assert.Equal(
            ["CK_Invitations_Kind", "CK_Invitations_KindRolesOrganization"],
            invitations.GetCheckConstraints().Select(c => c.Name!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AuthAuditLog_has_a_bigint_key_an_event_type_CHECK_json_details_and_both_indexes()
    {
        var audit = _model.FindEntityType(typeof(AuthAuditEntry))!;

        Assert.Equal(typeof(long), audit.FindPrimaryKey()!.Properties.Single().ClrType);
        Assert.Equal("json", audit.FindProperty(nameof(AuthAuditEntry.Details))!.GetColumnType());
        Assert.Equal(40, audit.FindProperty(nameof(AuthAuditEntry.EventType))!.GetMaxLength());
        var check = Assert.Single(audit.GetCheckConstraints());
        Assert.Equal("CK_AuthAuditLog_EventType", check.Name);
        Assert.All(Enum.GetNames<AuthAuditEventType>(), name => Assert.Contains($"'{name}'", check.Sql, StringComparison.Ordinal));

        var indexes = audit.GetIndexes().Select(i => string.Join(",", i.Properties.Select(p => p.Name))).ToList();
        Assert.Contains("TargetUserId,OccurredAt", indexes);
        Assert.Contains("OccurredAt", indexes);
    }
}
