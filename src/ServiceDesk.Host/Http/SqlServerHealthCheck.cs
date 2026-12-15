using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ServiceDesk.Host.Http;

/// <summary>Readiness: SQL Server is reachable with <c>ConnectionStrings:ServiceDesk</c> (ARCHITECTURE §3.5).</summary>
internal sealed class SqlServerHealthCheck(IConfiguration configuration) : IHealthCheck
{
    private const int _timeoutSeconds = 3;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString("ServiceDesk");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return HealthCheckResult.Unhealthy("The connection string is not configured.");
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            builder.ConnectTimeout = Math.Min(builder.ConnectTimeout, _timeoutSeconds);

            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = _timeoutSeconds;
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or ArgumentException)
        {
            // The exception is logged by the health check service; the HTTP response shows only the status.
            return HealthCheckResult.Unhealthy("SQL Server is not reachable.", ex);
        }
    }
}
