using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Directory;

/// <summary>B-017 AC 5 and AC 7: the <c>directory</c> schema (DATABASE §3) on real SQL Server.</summary>
[Collection(DirectoryCollectionDefinition.Name)]
public sealed class DirectorySchemaTests(DirectoryDatabase database) : IAsyncLifetime
{
    private const int _uniqueIndexViolation = 2601;
    private const int _primaryKeyViolation = 2627;
    private const int _constraintViolation = 547;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B017_migration_applies_to_an_empty_database_with_history_in_the_module_schema()
    {
        await using var connection = await database.OpenAsync();

        var applied = await DirectoryDatabase.ScalarAsync<string>(connection, "SELECT STRING_AGG(MigrationId, ',') FROM directory.__EFMigrationsHistory");
        Assert.Matches(@"^\d{14}_17_DirectorySchema$", applied);
        Assert.Equal(0, await DirectoryDatabase.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM sys.tables WHERE name = '__EFMigrationsHistory' AND SCHEMA_NAME(schema_id) <> 'directory'"));

        await using var services = ModuleServices.Build(database.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var registration = Assert.Single(services.GetServices<ModuleDbContextRegistration>(), r => r.Schema == "directory");
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(registration.DbContextType);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task B017_tables_have_the_DATABASE_3_columns()
    {
        await using var connection = await database.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT t.name + '.' + c.name + ' ' + ty.name
                + CASE WHEN ty.name IN ('nvarchar') THEN '(' + CAST(c.max_length / 2 AS varchar) + ')'
                       WHEN ty.name IN ('varchar') THEN '(' + CAST(c.max_length AS varchar) + ')'
                       WHEN ty.name = 'datetime2' THEN '(' + CAST(c.scale AS varchar) + ')'
                       ELSE '' END
                + CASE WHEN c.is_nullable = 1 THEN ' NULL' ELSE ' NOT NULL' END
                + CASE WHEN c.is_identity = 1 THEN ' IDENTITY' ELSE '' END
            FROM sys.columns c
            JOIN sys.tables t ON t.object_id = c.object_id
            JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE SCHEMA_NAME(t.schema_id) = 'directory' AND t.name <> '__EFMigrationsHistory'
            """;
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                columns.Add(reader.GetString(0));
            }
        }

        string[] expected =
        [
            "Organizations.Id int NOT NULL IDENTITY",
            "Organizations.Name nvarchar(150) NOT NULL",
            "Organizations.Type varchar(30) NOT NULL",
            "Organizations.IsActive bit NOT NULL",
            "Organizations.CreatedAt datetime2(3) NOT NULL",
            "Teams.Id int NOT NULL IDENTITY",
            "Teams.Name nvarchar(100) NOT NULL",
            "Teams.Description nvarchar(500) NULL",
            "Teams.IsActive bit NOT NULL",
            "Teams.CreatedAt datetime2(3) NOT NULL",
            "Teams.RowVersion timestamp NOT NULL",
            "TeamMemberships.TeamId int NOT NULL",
            "TeamMemberships.UserId uniqueidentifier NOT NULL",
            "TeamMemberships.IsLead bit NOT NULL",
            "TeamMemberships.AddedAt datetime2(3) NOT NULL",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), columns.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task B017_the_only_foreign_key_is_memberships_to_teams_with_no_action()
    {
        await using var connection = await database.OpenAsync();

        // UserId points to identity.Users across modules, so it has no foreign key (D-021).
        var foreignKeys = await DirectoryDatabase.ScalarAsync<string>(connection, """
            SELECT STRING_AGG(OBJECT_NAME(fk.parent_object_id) + '.' + COL_NAME(fkc.parent_object_id, fkc.parent_column_id)
                + '->' + OBJECT_NAME(fk.referenced_object_id) + ' ' + fk.delete_referential_action_desc, ',')
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
            WHERE SCHEMA_NAME(fk.schema_id) = 'directory'
            """);
        Assert.Equal("TeamMemberships.TeamId->Teams NO_ACTION", foreignKeys);
    }

    [Fact]
    public async Task B017_user_lookup_index_is_on_UserId_including_IsLead()
    {
        await using var connection = await database.OpenAsync();

        var columns = await DirectoryDatabase.ScalarAsync<string>(connection, """
            SELECT STRING_AGG(COL_NAME(ic.object_id, ic.column_id) + CASE WHEN ic.is_included_column = 1 THEN ' (included)' ELSE '' END, ',')
                WITHIN GROUP (ORDER BY ic.is_included_column, ic.key_ordinal)
            FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE i.object_id = OBJECT_ID('directory.TeamMemberships') AND i.name = 'IX_TeamMemberships_UserId'
            """);
        Assert.Equal("UserId,IsLead (included)", columns);
    }

    [Fact]
    public async Task B017_database_rejects_a_duplicate_team_name()
    {
        await database.InsertTeamAsync("Service Desk");

        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertTeamAsync("Service Desk"));

        Assert.Equal(_uniqueIndexViolation, error.Number);
        Assert.Contains("IX_Teams_Name", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B017_database_rejects_a_duplicate_organization_name()
    {
        await database.InsertOrganizationAsync("Contoso", "External");

        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertOrganizationAsync("Contoso", "Internal"));

        Assert.Equal(_uniqueIndexViolation, error.Number);
        Assert.Contains("IX_Organizations_Name", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Partner")]
    [InlineData("")]
    public async Task B017_database_rejects_an_organization_type_outside_the_CHECK(string type)
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertOrganizationAsync("Fabrikam", type));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("CK_Organizations_Type", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Internal")]
    [InlineData("External")]
    public async Task B017_database_accepts_each_organization_type(string type) =>
        Assert.True(await database.InsertOrganizationAsync($"Org {type}", type) > 0);

    [Fact]
    public async Task B017_database_rejects_a_duplicate_membership()
    {
        var team = await database.InsertTeamAsync("Network");
        var user = Guid.NewGuid();
        await database.InsertMembershipAsync(team, user, isLead: false);

        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertMembershipAsync(team, user, isLead: true));

        Assert.Equal(_primaryKeyViolation, error.Number);
        Assert.Contains("PK_TeamMemberships", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B017_database_rejects_a_membership_of_a_missing_team()
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertMembershipAsync(int.MaxValue, Guid.NewGuid(), isLead: false));

        Assert.Equal(_constraintViolation, error.Number);
        Assert.Contains("FK_TeamMemberships_Teams_TeamId", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B017_a_team_with_members_cannot_be_deleted()
    {
        var team = await database.InsertTeamAsync("Hardware");
        await database.InsertMembershipAsync(team, Guid.NewGuid(), isLead: false);
        await using var connection = await database.OpenAsync();

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            DirectoryDatabase.ExecuteAsync(connection, "DELETE FROM directory.Teams WHERE Id = @id", ("@id", team)));

        Assert.Equal(_constraintViolation, error.Number);
    }

    // N-10: the optimistic update EF issues for a Team (WHERE Id = @id AND RowVersion = @original) affects no row
    // once someone else has updated it. DirectoryModelTests shows EF maps RowVersion as that concurrency token.
    [Fact]
    public async Task B017_team_RowVersion_catches_a_concurrent_update()
    {
        var team = await database.InsertTeamAsync("Applications");
        await using var connection = await database.OpenAsync();
        const string read = "SELECT RowVersion FROM directory.Teams WHERE Id = @id";
        const string update = "UPDATE directory.Teams SET Name = @name WHERE Id = @id AND RowVersion = @version";

        var firstAdmin = await DirectoryDatabase.ScalarAsync<byte[]>(connection, read, ("@id", team));
        var secondAdmin = await DirectoryDatabase.ScalarAsync<byte[]>(connection, read, ("@id", team));

        Assert.Equal(1, await DirectoryDatabase.ExecuteAsync(connection, update, ("@name", "Apps"), ("@id", team), ("@version", firstAdmin)));
        Assert.Equal(0, await DirectoryDatabase.ExecuteAsync(connection, update, ("@name", "Applications 2"), ("@id", team), ("@version", secondAdmin)));

        var current = await DirectoryDatabase.ScalarAsync<byte[]>(connection, read, ("@id", team));
        Assert.NotEqual(firstAdmin, current);
        Assert.Equal("Apps", await DirectoryDatabase.ScalarAsync<string>(connection, "SELECT Name FROM directory.Teams WHERE Id = @id", ("@id", team)));
    }
}
