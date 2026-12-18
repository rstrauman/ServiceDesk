using Microsoft.Data.SqlClient;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>B-013 AC 1 and AC 3: <c>notifications.EmailMessages</c> as migrated by <c>13_EmailQueue</c> (DATABASE §6).</summary>
[Collection(NotificationsCollectionDefinition.Name)]
public sealed class NotificationsSchemaTests(NotificationsDatabase database) : IAsyncLifetime
{
    private const string _dedupeIndex = "UX_EmailMessages_SourceEventId_Template_ToAddress";
    private static readonly DateTime _t0 = new(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B013_EmailMessages_columns_match_DATABASE_6()
    {
        var columns = await StringsAsync("""
            SELECT c.name + ' ' + t.name + '(' + CAST(c.max_length AS varchar) + ',' + CAST(c.scale AS varchar) + ')'
                + IIF(c.is_nullable = 1, ' NULL', '') + IIF(c.is_identity = 1, ' IDENTITY', '')
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID('notifications.EmailMessages') ORDER BY c.column_id
            """);

        Assert.Equal(
            [
                "Id bigint(8,0) IDENTITY",
                "Template varchar(50,0)",
                "ToAddress nvarchar(512,0)",
                "Subject nvarchar(400,0)",
                "TextBody nvarchar(-1,0) NULL",
                "HtmlBody nvarchar(-1,0) NULL",
                "Status varchar(30,0)",
                "Attempts int(4,0)",
                "NextAttemptAt datetime2(7,3)",
                "LastError nvarchar(2000,0) NULL",
                "SourceEventId uniqueidentifier(16,0) NULL",
                "ContainsSecret bit(1,0)",
                "CreatedAt datetime2(7,3)",
                "SentAt datetime2(7,3) NULL",
            ],
            columns);
    }

    [Fact]
    public async Task B013_migration_13_EmailQueue_creates_the_status_check_and_both_filtered_indexes_and_no_outbox()
    {
        var migrations = await StringsAsync("SELECT MigrationId FROM notifications.__EFMigrationsHistory");
        var check = await StringsAsync("SELECT name + ' ' + definition FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID('notifications.EmailMessages')");
        var indexes = await StringsAsync("""
            SELECT i.name + IIF(i.is_unique = 1, ' UNIQUE', '') + ' (' +
                STRING_AGG(COL_NAME(ic.object_id, ic.column_id), ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) + ') WHERE ' + i.filter_definition
            FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE i.object_id = OBJECT_ID('notifications.EmailMessages') AND i.has_filter = 1
            GROUP BY i.name, i.is_unique, i.filter_definition ORDER BY i.name
            """);
        var tables = await StringsAsync("SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID('notifications') ORDER BY name");

        Assert.Matches(@"^\d{14}_13_EmailQueue$", Assert.Single(migrations));
        Assert.Equal(["CK_EmailMessages_Status ([Status]='Failed' OR [Status]='Sent' OR [Status]='Pending')"], check);
        Assert.Equal(
            [
                "IX_EmailMessages_Status_NextAttemptAt (Status, NextAttemptAt) WHERE ([Status]='Pending')",
                $"{_dedupeIndex} UNIQUE (SourceEventId, Template, ToAddress) WHERE ([SourceEventId] IS NOT NULL)",
            ],
            indexes);

        // D-047: auth emails never pass through an outbox; Notifications has none.
        Assert.Equal(["__EFMigrationsHistory", "EmailMessages"], tables);
    }

    [Fact]
    public async Task B013_duplicate_source_event_template_and_address_is_rejected_by_the_dedupe_index()
    {
        var eventId = Guid.CreateVersion7();
        await database.InsertEmailAsync("Pending", _t0, _t0, sourceEventId: eventId);

        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertEmailAsync("Pending", _t0, _t0, sourceEventId: eventId, toAddress: "ADA@example.test"));

        Assert.Equal(2601, error.Number);
        Assert.Contains($"'{_dedupeIndex}'", error.Message, StringComparison.Ordinal);
        await database.InsertEmailAsync("Pending", _t0, _t0, sourceEventId: eventId, toAddress: "bob@example.test");
        await database.InsertEmailAsync("Pending", _t0, _t0, sourceEventId: eventId, template: "TicketResolved");
        await database.InsertEmailAsync("Pending", _t0, _t0); // Auth emails have no source event: no dedupe.
        await database.InsertEmailAsync("Pending", _t0, _t0);
        Assert.Equal(5, (await database.EmailsAsync()).Count);
    }

    [Fact]
    public async Task B013_status_outside_Pending_Sent_Failed_is_rejected_by_the_check()
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => database.InsertEmailAsync("Bounced", _t0, _t0));

        Assert.Equal(547, error.Number);
        Assert.Contains("CK_EmailMessages_Status", error.Message, StringComparison.Ordinal);
    }

    private async Task<List<string>> StringsAsync(string sql)
    {
        await using var connection = await database.OpenAsync();
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Constant test SQL.
        command.CommandText = sql;
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var values = new List<string>();
        while (await reader.ReadAsync(Ct))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
