using Microsoft.Data.SqlClient;
using Respawn;
using Respawn.Graph;

namespace ServiceDesk.IntegrationTests.Sql;

/// <summary>
/// The standard SQL Server fixture (TESTING §3). Use one subclass per test collection
/// (<c>ICollectionFixture</c>): it creates a uniquely named database <c>sd_test_&lt;guid&gt;</c> on the server
/// from <c>SERVICEDESK_TEST_SQL</c>, creates the schema once, resets data between tests with Respawn
/// (<see cref="ResetAsync"/>), and drops the database at the end. It never touches any other database.
/// </summary>
public abstract class SqlServerTestDatabase : IAsyncLifetime
{
    public const string ServerVariable = "SERVICEDESK_TEST_SQL";
    private const string _defaultServer = @"Server=.\SQLEXPRESS;Database=master;Integrated Security=True;TrustServerCertificate=True";
    private const string _prefix = "sd_test_";

    private readonly string _masterConnectionString;
    private Respawner? _respawner;

    protected SqlServerTestDatabase()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } fromEnv ? fromEnv : _defaultServer;
        DatabaseName = $"{_prefix}{Guid.NewGuid():N}";
        _masterConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = "master" }.ConnectionString;
        ConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = DatabaseName }.ConnectionString;
    }

    public string DatabaseName { get; }

    public string ConnectionString { get; }

    /// <summary>The schemas Respawn clears between tests.</summary>
    protected abstract string[] Schemas { get; }

    /// <summary>Reference seed tables Respawn keeps between tests.</summary>
    protected virtual Table[] TablesToKeep => [];

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnMasterAsync($"CREATE DATABASE [{DatabaseName}]");
        await CreateSchemaAsync(CancellationToken.None);

        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = Schemas,
            TablesToIgnore = TablesToKeep,
        });
    }

    /// <summary>Deletes all data in <see cref="Schemas"/>. Call at the start of each test.</summary>
    public async Task ResetAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync(
            $"IF DB_ID(N'{DatabaseName}') IS NOT NULL BEGIN ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{DatabaseName}]; END");
        GC.SuppressFinalize(this);
    }

    /// <summary>Creates the schema in the new, empty database (EnsureCreated or migrations).</summary>
    protected abstract Task CreateSchemaAsync(CancellationToken cancellationToken);

    private async Task ExecuteOnMasterAsync(string sql)
    {
        // Guard: the name is generated above, so this can only ever be a throwaway test database.
        if (!DatabaseName.StartsWith(_prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refusing to touch database '{DatabaseName}'.");
        }

        await using var connection = new SqlConnection(_masterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // The only interpolated value is the generated sd_test_<guid> name.
        command.CommandText = sql;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }
}
