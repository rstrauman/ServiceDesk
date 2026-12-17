using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Host.Persistence;

/// <summary>
/// The DATABASE §1 provider settings for every module DbContext: SQL Server on <c>ConnectionStrings:ServiceDesk</c>,
/// compatibility level 170 (native <c>json</c>), and <c>__EFMigrationsHistory</c> in the module's own schema.
/// Migrations come from the context's assembly (the module's <c>Infrastructure/Migrations/</c>).
/// </summary>
/// <remarks>
/// It lives in the Host because the SQL Server provider package is not allowed in SharedKernel (ARCHITECTURE §2.5,
/// D-044) and the Host owns the connection string. Without a connection string (the OpenAPI export, <c>dotnet ef</c>
/// design time) the provider is configured anyway, so the model can be built; using the database then fails.
/// </remarks>
internal sealed class SqlServerModuleDatabaseProvider(IConfiguration configuration) : IModuleDatabaseProvider
{
    public const int CompatibilityLevel = 170;

    public void Configure(DbContextOptionsBuilder options, string schema)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        void Sql(SqlServerDbContextOptionsBuilder sql) => sql
            .UseCompatibilityLevel(CompatibilityLevel)
            .MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema);

        var connectionString = configuration.GetConnectionString("ServiceDesk");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            options.UseSqlServer(Sql);
        }
        else
        {
            options.UseSqlServer(connectionString, Sql);
        }
    }
}
