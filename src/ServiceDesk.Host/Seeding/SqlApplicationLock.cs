using System.Data;
using Microsoft.Data.SqlClient;

namespace ServiceDesk.Host.Seeding;

/// <summary>
/// An exclusive, session-owned SQL Server application lock (<c>sp_getapplock</c>) held on a dedicated,
/// unpooled connection. Disposing releases it; closing the connection would release it too, so a crashed
/// holder never leaves the lock behind. The lock is per database, which is exactly the scope instances share.
/// </summary>
internal sealed class SqlApplicationLock : IAsyncDisposable
{
    private readonly SqlConnection _connection;
    private readonly string _resource;

    private SqlApplicationLock(SqlConnection connection, string resource) => (_connection, _resource) = (connection, resource);

    /// <summary>Waits up to <paramref name="timeout"/> for the lock; throws <see cref="TimeoutException"/> if it isn't granted.</summary>
    public static async Task<SqlApplicationLock> AcquireAsync(string connectionString, string resource, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Unpooled: a pooled connection keeps its session (and a session lock) alive after Close until it is reused.
        var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "sp_getapplock";
            command.CommandType = CommandType.StoredProcedure;
            command.CommandTimeout = (int)Math.Ceiling(timeout.TotalSeconds) + 30; // Outlast the lock wait.
            command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resource });
            command.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.VarChar, 32) { Value = "Exclusive" });
            command.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Session" });
            command.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = (int)Math.Min(int.MaxValue, timeout.TotalMilliseconds) });
            var result = command.Parameters.Add(new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });
            await command.ExecuteNonQueryAsync(cancellationToken);

            // 0 = granted, 1 = granted after waiting; -1 timeout, -2 cancelled, -3 deadlock victim, -999 error.
            var code = (int)result.Value;
            if (code < 0)
            {
                throw code == -1
                    ? new TimeoutException($"The application lock '{resource}' was not granted within {timeout}.")
                    : new InvalidOperationException($"sp_getapplock for '{resource}' failed with result {code}.");
            }

            return new SqlApplicationLock(connection, resource);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_connection.State == ConnectionState.Open)
            {
                await using var command = _connection.CreateCommand();
                command.CommandText = "sp_releaseapplock";
                command.CommandType = CommandType.StoredProcedure;
                command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = _resource });
                command.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Session" });
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
        catch (SqlException)
        {
            // A broken connection has already lost its session, and with it the lock. Don't mask the original outcome.
        }
        finally
        {
            await _connection.DisposeAsync(); // Unpooled: closing ends the session, which releases the lock regardless.
        }
    }
}
