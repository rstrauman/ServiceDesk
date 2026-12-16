using Microsoft.Data.SqlClient;

namespace ServiceDesk.Host.Http;

/// <summary>
/// D-045 (as amended 2026-12-15): outside Development the connection to SQL Server must be encrypted and the
/// server certificate validated. <c>TrustServerCertificate=True</c> and <c>Encrypt=False/Optional</c> are only
/// for local SQL Server Express, so startup fails if the connection string carries either. The message names
/// the setting only, never the connection string.
/// </summary>
internal static class ProductionDatabaseGuard
{
    public static void Validate(IConfiguration configuration, string environmentName)
    {
        var connectionString = configuration.GetConnectionString("ServiceDesk");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return; // Nothing to connect to; /health/ready reports it.
        }

        var builder = new SqlConnectionStringBuilder(connectionString);
        if (builder.TrustServerCertificate)
        {
            throw Refuse("sets TrustServerCertificate=True", environmentName);
        }

        if (builder.Encrypt != SqlConnectionEncryptOption.Mandatory && builder.Encrypt != SqlConnectionEncryptOption.Strict)
        {
            throw Refuse($"sets Encrypt={builder.Encrypt}; use Encrypt=True or Encrypt=Strict", environmentName);
        }
    }

    private static InvalidOperationException Refuse(string problem, string environmentName) =>
        new($"ConnectionStrings:ServiceDesk {problem}, which is only allowed in Development (environment: {environmentName}). "
            + "Connect with encryption and a server certificate the host trusts (D-045).");
}
