using Microsoft.Data.SqlClient;
using ServiceDesk.IntegrationTests.Sql;

namespace ServiceDesk.IntegrationTests.Directory;

/// <summary>One migrated database for the Directory collection, with raw-SQL helpers (Directory's DbContext is internal).</summary>
public sealed class DirectoryDatabase : SqlServerTestDatabase
{
    public async Task<int> InsertTeamAsync(string name, bool isActive = true, string? description = null)
    {
        await using var connection = await OpenAsync();
        return await ScalarAsync<int>(
            connection,
            "INSERT INTO directory.Teams (Name, Description, IsActive, CreatedAt) OUTPUT INSERTED.Id VALUES (@name, @description, @active, SYSUTCDATETIME())",
            ("@name", name),
            ("@description", (object?)description ?? DBNull.Value),
            ("@active", isActive));
    }

    public async Task<int> InsertOrganizationAsync(string name, string type, bool isActive = true)
    {
        await using var connection = await OpenAsync();
        return await ScalarAsync<int>(
            connection,
            "INSERT INTO directory.Organizations (Name, Type, IsActive, CreatedAt) OUTPUT INSERTED.Id VALUES (@name, @type, @active, SYSUTCDATETIME())",
            ("@name", name),
            ("@type", type),
            ("@active", isActive));
    }

    public async Task InsertMembershipAsync(int teamId, Guid userId, bool isLead)
    {
        await using var connection = await OpenAsync();
        await ExecuteAsync(
            connection,
            "INSERT INTO directory.TeamMemberships (TeamId, UserId, IsLead, AddedAt) VALUES (@team, @user, @lead, SYSUTCDATETIME())",
            ("@team", teamId),
            ("@user", userId),
            ("@lead", isLead));
    }

    public async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    public static async Task<T> ScalarAsync<T>(SqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public static async Task<int> ExecuteAsync(SqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static SqlCommand Command(SqlConnection connection, string sql, (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
#pragma warning disable CA2100 // Test SQL is constant; values are parameters.
        command.CommandText = sql;
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }
}

[CollectionDefinition(Name)]
public sealed class DirectoryCollectionDefinition : ICollectionFixture<DirectoryDatabase>
{
    public const string Name = "Directory";
}
