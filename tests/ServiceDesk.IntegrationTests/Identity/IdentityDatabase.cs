using Microsoft.Data.SqlClient;
using ServiceDesk.IntegrationTests.Sql;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>One migrated database for the Identity collection, with raw-SQL helpers (Identity's DbContext is internal).</summary>
public sealed class IdentityDatabase : SqlServerTestDatabase
{
    public async Task<Guid> InsertUserAsync(
        string email,
        string kind = "Staff",
        int? organizationId = null,
        string displayName = "Test User",
        bool isActive = true,
        string? passwordHash = null,
        bool emailConfirmed = true)
    {
        var id = Guid.NewGuid();
        await using var connection = await OpenAsync();
        await ExecuteAsync(
            connection,
            """
            INSERT INTO [identity].Users (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount,
                DisplayName, Kind, OrganizationId, IsActive, CreatedAt)
            VALUES (@id, @email, UPPER(@email), @email, UPPER(@email), @confirmed, @hash, NEWID(), NEWID(), 0, 0, 1, 0,
                @name, @kind, @org, @active, SYSUTCDATETIME())
            """,
            ("@id", id),
            ("@email", email),
            ("@hash", (object?)passwordHash ?? DBNull.Value),
            ("@name", displayName),
            ("@kind", kind),
            ("@org", (object?)organizationId ?? DBNull.Value),
            ("@active", isActive),
            ("@confirmed", emailConfirmed));
        return id;
    }

    public async Task<Guid> InsertRoleAsync(string name)
    {
        var id = Guid.NewGuid();
        await using var connection = await OpenAsync();
        await ExecuteAsync(
            connection,
            "INSERT INTO [identity].Roles (Id, Name, NormalizedName, ConcurrencyStamp) VALUES (@id, @name, UPPER(@name), NEWID())",
            ("@id", id),
            ("@name", name));
        return id;
    }

    public async Task AddToRoleAsync(Guid userId, string role)
    {
        await using var connection = await OpenAsync();
        await ExecuteAsync(
            connection,
            "INSERT INTO [identity].UserRoles (UserId, RoleId) SELECT @user, Id FROM [identity].Roles WHERE NormalizedName = UPPER(@role)",
            ("@user", userId),
            ("@role", role));
    }

    public async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = Command(connection, sql, parameters);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        return await ExecuteAsync(connection, sql, parameters);
    }

    /// <summary>Every row of a one-column query, as strings.</summary>
    public async Task<List<string>> ColumnAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = Command(connection, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return values;
    }

    private static async Task<int> ExecuteAsync(SqlConnection connection, string sql, params (string Name, object Value)[] parameters)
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
public sealed class IdentityCollectionDefinition : ICollectionFixture<IdentityDatabase>
{
    public const string Name = "Identity";
}
