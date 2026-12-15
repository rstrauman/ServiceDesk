using Microsoft.Data.SqlClient;

namespace ServiceDesk.IntegrationTests.Database;

/// <summary>The test SQL Server has Full-Text Search installed (D-020, TESTING §3; the CI image comes from .github/docker/mssql-fts).</summary>
public sealed class FullTextSearchTests
{
    private const string _defaultTestSql = @"Server=.\SQLEXPRESS;Database=master;Integrated Security=True;TrustServerCertificate=True";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string TestSql =>
        Environment.GetEnvironmentVariable("SERVICEDESK_TEST_SQL") is { Length: > 0 } fromEnv ? fromEnv : _defaultTestSql;

    [Fact]
    public async Task ServerProperty_IsFullTextInstalled_Returns1()
    {
        await using var connection = new SqlConnection(TestSql);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("SELECT CAST(SERVERPROPERTY('IsFullTextInstalled') AS int);", connection);

        var result = await command.ExecuteScalarAsync(Ct);

        Assert.Equal(1, result);
    }
}
