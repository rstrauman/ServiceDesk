using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>B-011 AC 1, 2, 4, 5: the <c>identity</c> schema (DATABASE §2) on real SQL Server.</summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class IdentitySchemaTests(IdentityDatabase database) : IAsyncLifetime
{
    private const int _uniqueIndexViolation = 2601;
    private const int _constraintViolation = 547;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B011_migration_applies_to_an_empty_database_with_history_in_the_identity_schema()
    {
        var applied = await database.ColumnAsync("SELECT MigrationId FROM [identity].__EFMigrationsHistory ORDER BY MigrationId");
        Assert.Matches(@"^\d{14}_11_IdentitySchema$", applied[0]);

        await using var services = ModuleServices.Build(database.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var registration = Assert.Single(services.GetServices<ModuleDbContextRegistration>(), r => r.Schema == "identity");
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(registration.DbContextType);
        Assert.Equal("IdentityDbContext", registration.DbContextType.Name);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task B011_identity_tables_are_renamed_into_the_schema()
    {
        var tables = await database.ColumnAsync("SELECT name FROM sys.tables WHERE SCHEMA_NAME(schema_id) = 'identity' ORDER BY name");

        Assert.Equal(
            ["__EFMigrationsHistory", "AuthAuditLog", "DataProtectionKeys", "Invitations", "RoleClaims", "Roles", "Sessions", "UserClaims", "UserLogins", "UserRoles", "Users", "UserTokens"],
            tables);
        Assert.Empty(await database.ColumnAsync("SELECT name FROM sys.tables WHERE name LIKE 'AspNet%'"));
    }

    [Fact]
    public async Task B012_migration_12_SignInSessions_creates_the_key_and_session_tables()
    {
        var applied = await database.ColumnAsync("SELECT MigrationId FROM [identity].__EFMigrationsHistory ORDER BY MigrationId");
        Assert.Contains(applied, id => System.Text.RegularExpressions.Regex.IsMatch(id, @"^\d{14}_12_SignInSessions$"));

        var columns = await database.ColumnAsync("""
            SELECT c.name + ' ' + ty.name + CASE WHEN c.max_length = -1 THEN '(max)' ELSE '' END
                + CASE WHEN c.is_nullable = 1 THEN ' NULL' ELSE ' NOT NULL' END
                + CASE WHEN c.is_identity = 1 THEN ' IDENTITY' ELSE '' END
            FROM sys.columns c
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID('[identity].DataProtectionKeys')
            ORDER BY c.column_id
            """);
        Assert.Equal(["Id int NOT NULL IDENTITY", "FriendlyName nvarchar(max) NULL", "Xml nvarchar(max) NULL"], columns);

        var sessions = await database.ColumnAsync("""
            SELECT c.name + ' ' + ty.name
                + CASE WHEN c.max_length = -1 THEN '(max)'
                       WHEN ty.name IN ('binary', 'varbinary') THEN '(' + CAST(c.max_length AS varchar) + ')'
                       WHEN ty.name = 'datetime2' THEN '(' + CAST(c.scale AS varchar) + ')'
                       ELSE '' END
                + CASE WHEN c.is_nullable = 1 THEN ' NULL' ELSE ' NOT NULL' END
            FROM sys.columns c
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID('[identity].Sessions')
            ORDER BY c.column_id
            """);
        Assert.Equal(
            [
                "Id binary(32) NOT NULL", "UserId uniqueidentifier NOT NULL", "Ticket varbinary(max) NOT NULL",
                "CreatedAt datetime2(3) NOT NULL", "LastSeenAt datetime2(3) NOT NULL", "ExpiresAt datetime2(3) NOT NULL",
            ],
            sessions);
        Assert.Equal(
            ["IX_Sessions_ExpiresAt", "IX_Sessions_UserId"],
            await database.ColumnAsync("SELECT name FROM sys.indexes WHERE object_id = OBJECT_ID('[identity].Sessions') AND is_primary_key = 0 AND name IS NOT NULL ORDER BY name"));
        Assert.Equal(
            ["FK_Sessions_Users_UserId NO_ACTION"],
            await database.ColumnAsync("SELECT CONCAT(name COLLATE DATABASE_DEFAULT, ' ', delete_referential_action_desc COLLATE DATABASE_DEFAULT) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID('[identity].Sessions')"));
    }

    [Fact]
    public async Task B011_profile_invitation_and_audit_columns_match_DATABASE_2()
    {
        var columns = await database.ColumnAsync("""
            SELECT t.name + '.' + c.name + ' ' + ty.name
                + CASE WHEN ty.name = 'nvarchar' THEN '(' + CAST(c.max_length / 2 AS varchar) + ')'
                       WHEN ty.name IN ('varchar', 'binary') THEN '(' + CAST(c.max_length AS varchar) + ')'
                       WHEN ty.name = 'datetime2' THEN '(' + CAST(c.scale AS varchar) + ')'
                       ELSE '' END
                + CASE WHEN c.is_nullable = 1 THEN ' NULL' ELSE ' NOT NULL' END
                + CASE WHEN c.is_identity = 1 THEN ' IDENTITY' ELSE '' END
            FROM sys.columns c
            JOIN sys.tables t ON t.object_id = c.object_id
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE SCHEMA_NAME(t.schema_id) = 'identity' AND t.name IN ('Users', 'Invitations', 'AuthAuditLog')
            """);

        string[] expected =
        [
            "Users.Id uniqueidentifier NOT NULL",
            "Users.Email nvarchar(256) NULL",
            "Users.NormalizedEmail nvarchar(256) NULL",
            "Users.DisplayName nvarchar(100) NOT NULL",
            "Users.Kind varchar(30) NOT NULL",
            "Users.OrganizationId int NULL",
            "Users.IsActive bit NOT NULL",
            "Users.CreatedAt datetime2(3) NOT NULL",
            "Users.DeactivatedAt datetime2(3) NULL",
            "Users.LastLoginAt datetime2(3) NULL",
            "Invitations.Id int NOT NULL IDENTITY",
            "Invitations.Email nvarchar(256) NOT NULL",
            "Invitations.Kind varchar(30) NOT NULL",
            "Invitations.Roles varchar(100) NULL",
            "Invitations.OrganizationId int NULL",
            "Invitations.TokenHash binary(32) NOT NULL",
            "Invitations.ExpiresAt datetime2(3) NOT NULL",
            "Invitations.AcceptedAt datetime2(3) NULL",
            "Invitations.RevokedAt datetime2(3) NULL",
            "Invitations.CreatedById uniqueidentifier NOT NULL",
            "Invitations.CreatedAt datetime2(3) NOT NULL",
            "AuthAuditLog.Id bigint NOT NULL IDENTITY",
            "AuthAuditLog.EventType varchar(40) NOT NULL",
            "AuthAuditLog.ActorUserId uniqueidentifier NULL",
            "AuthAuditLog.TargetUserId uniqueidentifier NULL",
            "AuthAuditLog.OccurredAt datetime2(3) NOT NULL",
            "AuthAuditLog.IpAddress varchar(45) NULL",
            "AuthAuditLog.Details json NULL",
        ];
        Assert.All(expected, column => Assert.Contains(column, columns));
        Assert.Equal(11, columns.Count(c => c.StartsWith("Invitations.", StringComparison.Ordinal)));
        Assert.Equal(7, columns.Count(c => c.StartsWith("AuthAuditLog.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task B011_a_staff_user_and_requesters_with_or_without_an_organization_are_accepted()
    {
        await database.InsertUserAsync("staff@example.test", "Staff");
        await database.InsertUserAsync("consumer@example.test", "Requester");
        await database.InsertUserAsync("member@example.test", "Requester", organizationId: 12);

        Assert.Equal(3, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
    }

    // D-009: staff have no requester organization.
    [Fact]
    public async Task B011_database_rejects_a_staff_user_with_an_organization()
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertUserAsync("staff@example.test", "Staff", organizationId: 12));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("CK_Users_StaffHasNoOrganization", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("")]
    public async Task B011_database_rejects_a_user_kind_outside_the_CHECK(string kind)
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertUserAsync("x@example.test", kind));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("CK_Users_Kind", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B011_database_rejects_a_duplicate_normalized_email()
    {
        await database.InsertUserAsync("dup@example.test");
        await database.ExecuteAsync("UPDATE [identity].Users SET UserName = 'first', NormalizedUserName = 'FIRST'");

        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertUserAsync("DUP@example.test"));

        Assert.Equal(_uniqueIndexViolation, error.Number);
        Assert.Contains("IX_Users_NormalizedEmail", error.Message, StringComparison.Ordinal);
    }

    // D-021: organizations live in the Directory module, so OrganizationId takes any value.
    [Fact]
    public async Task B011_OrganizationId_has_no_foreign_key_and_every_foreign_key_stays_in_the_schema()
    {
        await database.InsertUserAsync("member@example.test", "Requester", organizationId: int.MaxValue);

        var foreignKeys = await database.ColumnAsync("""
            SELECT OBJECT_NAME(fk.parent_object_id) + '.' + COL_NAME(fkc.parent_object_id, fkc.parent_column_id) + '->'
                + OBJECT_SCHEMA_NAME(fk.referenced_object_id) + '.' + OBJECT_NAME(fk.referenced_object_id)
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
            WHERE SCHEMA_NAME(fk.schema_id) = 'identity'
            """);
        Assert.NotEmpty(foreignKeys);
        Assert.All(foreignKeys, fk => Assert.Contains("->identity.", fk, StringComparison.Ordinal));
        Assert.Equal(0, await database.ScalarAsync<int>("""
            SELECT COUNT(*) FROM sys.foreign_key_columns fkc
            WHERE fkc.parent_object_id = OBJECT_ID('[identity].Users') AND COL_NAME(fkc.parent_object_id, fkc.parent_column_id) = 'OrganizationId'
            """));
    }

    [Fact]
    public async Task B011_database_rejects_a_duplicate_invitation_token_hash()
    {
        var admin = await database.InsertUserAsync("admin@example.test");
        var hash = new byte[32];
        hash[0] = 42;
        await InsertInvitationAsync(admin, hash);

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertInvitationAsync(admin, hash));

        Assert.Equal(_uniqueIndexViolation, error.Number);
        Assert.Contains("IX_Invitations_TokenHash", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B011_pending_invitations_are_found_by_a_filtered_email_index()
    {
        var definition = await database.ScalarAsync<string>("""
            SELECT filter_definition FROM sys.indexes
            WHERE object_id = OBJECT_ID('[identity].Invitations') AND name = 'IX_Invitations_Email' AND has_filter = 1 AND is_unique = 0
            """);

        Assert.Equal("([AcceptedAt] IS NULL AND [RevokedAt] IS NULL)", definition);
    }

    [Fact]
    public async Task B011_database_rejects_an_invitation_kind_outside_the_CHECK()
    {
        var admin = await database.InsertUserAsync("admin@example.test");

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertInvitationAsync(admin, new byte[32], kind: "Admin"));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("CK_Invitations_Kind", error.Message, StringComparison.Ordinal);
    }

    // Security review finding 4: staff invitations carry roles and no organization; requester invitations no roles.
    [Theory]
    [InlineData("Staff", "Agent", null)]
    [InlineData("Staff", "Agent,TeamLead", null)]
    [InlineData("Requester", null, null)]
    [InlineData("Requester", null, 12)]
    public async Task B011_invitation_kind_roles_and_organization_combinations_that_fit_are_accepted(string kind, string? roles, int? organizationId)
    {
        var admin = await database.InsertUserAsync("admin@example.test");

        Assert.Equal(1, await InsertInvitationAsync(admin, RandomHash(), kind, roles, organizationId));
    }

    [Theory]
    [InlineData("Staff", null, null)] // staff without roles
    [InlineData("Staff", "Agent", 12)] // staff with an organization
    [InlineData("Requester", "Agent", null)] // requester with roles
    [InlineData("Requester", "Agent", 12)]
    public async Task B011_database_rejects_an_invitation_whose_roles_or_organization_do_not_fit_its_kind(string kind, string? roles, int? organizationId)
    {
        var admin = await database.InsertUserAsync("admin@example.test");

        var error = await Assert.ThrowsAsync<SqlException>(() => InsertInvitationAsync(admin, RandomHash(), kind, roles, organizationId));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("CK_Invitations_KindRolesOrganization", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B011_audit_log_accepts_each_event_type_with_json_details_and_rejects_others()
    {
        string[] types =
        [
            "LoginSucceeded", "LoginFailed", "LockedOut", "Logout", "PasswordResetRequested", "PasswordResetCompleted",
            "InvitationSent", "InvitationAccepted", "RoleChanged", "UserDeactivated", "UserReactivated",
        ];
        foreach (var type in types)
        {
            await InsertAuditAsync(type, """{"invitationId":1}""");
        }

        Assert.Equal(types.Length, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE JSON_VALUE(Details, '$.invitationId') = '1'"));

        var unknown = await Assert.ThrowsAsync<SqlException>(() => InsertAuditAsync("PasswordChanged", null));
        Assert.Equal(_constraintViolation, unknown.Number);
        Assert.Contains("CK_AuthAuditLog_EventType", unknown.Message, StringComparison.Ordinal);

        // The json type refuses anything that is not JSON.
        await Assert.ThrowsAsync<SqlException>(() => InsertAuditAsync("LoginFailed", "not json"));
    }

    [Fact]
    public async Task B011_audit_log_has_the_target_and_time_indexes()
    {
        var indexes = await database.ColumnAsync("""
            SELECT STRING_AGG(COL_NAME(ic.object_id, ic.column_id), ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
            FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE i.object_id = OBJECT_ID('[identity].AuthAuditLog') AND i.is_primary_key = 0
            GROUP BY i.name
            """);

        Assert.Contains("TargetUserId,OccurredAt", indexes);
        Assert.Contains("OccurredAt", indexes);
    }

    private Task<int> InsertInvitationAsync(Guid createdBy, byte[] tokenHash, string kind = "Staff", string? roles = "Agent", int? organizationId = null) =>
        database.ExecuteAsync(
            """
            INSERT INTO [identity].Invitations (Email, Kind, Roles, OrganizationId, TokenHash, ExpiresAt, CreatedById, CreatedAt)
            VALUES ('invitee@example.test', @kind, @roles, @org, @hash, DATEADD(day, 7, SYSUTCDATETIME()), @by, SYSUTCDATETIME())
            """,
            ("@kind", kind),
            ("@roles", (object?)roles ?? DBNull.Value),
            ("@org", (object?)organizationId ?? DBNull.Value),
            ("@hash", tokenHash),
            ("@by", createdBy));

    private static byte[] RandomHash() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

    private Task<int> InsertAuditAsync(string eventType, string? details) =>
        database.ExecuteAsync(
            "INSERT INTO [identity].AuthAuditLog (EventType, OccurredAt, IpAddress, Details) VALUES (@type, SYSUTCDATETIME(), '203.0.113.1', @details)",
            ("@type", eventType),
            ("@details", (object?)details ?? DBNull.Value));
}
