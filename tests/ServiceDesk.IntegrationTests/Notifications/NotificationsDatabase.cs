using Microsoft.Data.SqlClient;
using ServiceDesk.IntegrationTests.Sql;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>One migrated database for the Notifications collection, with raw-SQL helpers (the module's DbContext is internal).</summary>
public sealed class NotificationsDatabase : SqlServerTestDatabase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    /// <summary>Inserts an email row as the module would have written it.</summary>
    public async Task<long> InsertEmailAsync(
        string status,
        DateTime createdAt,
        DateTime nextAttemptAt,
        DateTime? sentAt = null,
        Guid? sourceEventId = null,
        string template = "AgentReplied",
        string toAddress = "ada@example.test",
        bool containsSecret = false,
        bool withBody = true)
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO notifications.EmailMessages
                (Template, ToAddress, Subject, TextBody, HtmlBody, Status, Attempts, NextAttemptAt, SourceEventId, ContainsSecret, CreatedAt, SentAt)
            OUTPUT INSERTED.Id
            VALUES (@template, @to, N'Subject', IIF(@body = 1, N'text body', NULL), IIF(@body = 1, N'<p>html body</p>', NULL),
                    @status, 0, @next, @source, @secret, @created, @sent)
            """;
        command.Parameters.AddWithValue("@template", template);
        command.Parameters.AddWithValue("@to", toAddress);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@next", nextAttemptAt);
        command.Parameters.AddWithValue("@source", (object?)sourceEventId ?? DBNull.Value);
        command.Parameters.AddWithValue("@secret", containsSecret);
        command.Parameters.AddWithValue("@body", withBody);
        command.Parameters.AddWithValue("@created", createdAt);
        command.Parameters.AddWithValue("@sent", (object?)sentAt ?? DBNull.Value);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    public async Task<IReadOnlyList<EmailRow>> EmailsAsync()
    {
        await using var connection = await OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Template, ToAddress, Subject, TextBody, HtmlBody, Status, Attempts, NextAttemptAt, LastError, SourceEventId, ContainsSecret, CreatedAt, SentAt
            FROM notifications.EmailMessages ORDER BY Id
            """;
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<EmailRow>();
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(new EmailRow(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetString(6),
                reader.GetInt32(7),
                reader.GetDateTime(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetGuid(10),
                reader.GetBoolean(11),
                reader.GetDateTime(12),
                reader.IsDBNull(13) ? null : reader.GetDateTime(13)));
        }

        return rows;
    }
}

public sealed record EmailRow(
    long Id,
    string Template,
    string ToAddress,
    string Subject,
    string? TextBody,
    string? HtmlBody,
    string Status,
    int Attempts,
    DateTime NextAttemptAt,
    string? LastError,
    Guid? SourceEventId,
    bool ContainsSecret,
    DateTime CreatedAt,
    DateTime? SentAt);

[CollectionDefinition(Name)]
public sealed class NotificationsCollectionDefinition : ICollectionFixture<NotificationsDatabase>
{
    public const string Name = "Notifications";
}
