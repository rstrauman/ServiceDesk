using Microsoft.Data.SqlClient;

namespace ServiceDesk.Host.Http;

/// <summary>
/// D-045: in Production the SQL Server certificate must be validated. <c>TrustServerCertificate=True</c> is
/// only for local SQL Server Express, so startup fails if the Production connection string carries it.
/// </summary>
internal static class ProductionDatabaseGuard
{
    public static void Validate(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ServiceDesk");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return; // Nothing to connect to; /health/ready reports it.
        }

        if (new SqlConnectionStringBuilder(connectionString).TrustServerCertificate)
        {
            throw new InvalidOperationException(
                "ConnectionStrings:ServiceDesk sets TrustServerCertificate=True, which is not allowed in Production. "
                + "Use a server certificate the host trusts (D-045).");
        }
    }
}
