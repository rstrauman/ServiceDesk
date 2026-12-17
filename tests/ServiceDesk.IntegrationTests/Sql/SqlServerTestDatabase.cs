using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Respawn;
using Respawn.Graph;
using ServiceDesk.Host.Persistence;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Sql;

/// <summary>
/// The standard SQL Server fixture (TESTING §3). Use one subclass per test collection
/// (<c>ICollectionFixture</c>): it creates a uniquely named database <c>sd_test_&lt;guid&gt;</c> on the server
/// from <c>SERVICEDESK_TEST_SQL</c>, applies every module's migrations once (the same modules as Program, B-017),
/// then <see cref="CreateSchemaAsync"/> for test-only tables, resets data between tests with Respawn
/// (<see cref="ResetAsync"/>, which keeps each module's <c>__EFMigrationsHistory</c>), and drops the database at
/// the end. It never touches any other database.
/// </summary>
public abstract class SqlServerTestDatabase : IAsyncLifetime
{
    public const string ServerVariable = "SERVICEDESK_TEST_SQL";
    private const string _defaultServer = @"Server=.\SQLEXPRESS;Database=master;Integrated Security=True;TrustServerCertificate=True";
    private const string _prefix = "sd_test_";

    private readonly string _masterConnectionString;
    private Respawner? _respawner;
    private string[] _moduleSchemas = [];

    protected SqlServerTestDatabase()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } fromEnv ? fromEnv : _defaultServer;
        DatabaseName = $"{_prefix}{Guid.NewGuid():N}";
        _masterConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = "master" }.ConnectionString;
        ConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = DatabaseName }.ConnectionString;
    }

    public string DatabaseName { get; }

    public string ConnectionString { get; }

    /// <summary>Test-only schemas Respawn clears between tests, besides the module schemas.</summary>
    protected virtual string[] Schemas => [];

    /// <summary>Reference seed tables Respawn keeps between tests.</summary>
    protected virtual Table[] TablesToKeep => [];

    /// <summary>
    /// <see langword="false"/> leaves the new database empty, for tests of the startup migrations themselves.
    /// </summary>
    protected virtual bool ApplyModuleMigrations => true;

    public async ValueTask InitializeAsync()
    {
        await ExecuteOnMasterAsync($"CREATE DATABASE [{DatabaseName}]");
        if (ApplyModuleMigrations)
        {
            await using var services = ModuleServices.Build(ConnectionString);
            var migrator = services.GetRequiredService<ModuleMigrator>();
            await migrator.MigrateAllAsync(CancellationToken.None);
            _moduleSchemas = [.. migrator.Registrations.Select(r => r.Schema)];
        }

        await CreateSchemaAsync(CancellationToken.None);
    }

    /// <summary>Deletes all data in the module schemas and <see cref="Schemas"/>. Call at the start of each test.</summary>
    public async Task ResetAsync()
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = [.. _moduleSchemas, .. Schemas],
            TablesToIgnore = [.. TablesToKeep, .. _moduleSchemas.Select(s => new Table(s, HistoryRepository.DefaultTableName))],
        });
        await _respawner.ResetAsync(connection);
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync(
            $"IF DB_ID(N'{DatabaseName}') IS NOT NULL BEGIN ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{DatabaseName}]; END");
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Creates test-only tables after the module migrations. The database already has tables, so a test
    /// DbContext must use <c>IRelationalDatabaseCreator.CreateTablesAsync</c>, not <c>EnsureCreated</c> (a no-op then).
    /// </summary>
    protected virtual Task CreateSchemaAsync(CancellationToken cancellationToken) => Task.CompletedTask;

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
