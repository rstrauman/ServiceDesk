using Microsoft.Extensions.Logging;
using ServiceDesk.IntegrationTests.Outbox;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>
/// B-013 AC 5, AC 7 and AC 9 against SQL Server: the real sender and retention jobs, the real MailKit transport and a
/// <see cref="FakeSmtpServer"/>, on a fake clock (ARCHITECTURE §3.2, D-040, D-047).
/// </summary>
[Collection(NotificationsCollectionDefinition.Name)]
public sealed class EmailJobsTests(NotificationsDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset _t0 = EmailTestHost.Start;
    private static readonly TimeSpan _sweep = EmailTestHost.Sweep;

    private static AuthEmail Reset(string to = "ada@example.test") =>
        new(to, AuthEmailKind.PasswordReset, "Reset your password", "Reset: https://sd.example.test/r?token=tok-123", "<p><a href=\"https://sd.example.test/r?token=tok-123\">Reset</a></p>");

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task B013_queued_auth_email_is_sent_over_SMTP_at_once_and_its_secret_bodies_are_nulled()
    {
        await using var smtp = new FakeSmtpServer();
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", smtp.Port);
        await host.WaitUntilIdleAsync(_t0 + _sweep);

        await host.QueueAsync(Reset());

        // The fake clock never moves, so only the signal can have woken the sender.
        await OutboxTestHost.EventuallyAsync(
            async () => (await database.EmailsAsync()).SingleOrDefault()?.Status == "Sent", () => "email sent");
        Assert.Equal(_t0, host.Time.GetUtcNow());
        var mail = Assert.Single(smtp.Messages);
        Assert.Equal("ada@example.test", mail.To.Mailboxes.Single().Address);
        Assert.Equal("noreply@servicedesk.test", mail.From.Mailboxes.Single().Address);
        Assert.Equal("Reset your password", mail.Subject);
        Assert.Contains("token=tok-123", mail.TextBody, StringComparison.Ordinal);
        Assert.Contains("token=tok-123", mail.HtmlBody, StringComparison.Ordinal);

        var row = Assert.Single(await database.EmailsAsync());
        Assert.Equal(_t0.UtcDateTime, row.SentAt);
        Assert.Equal(1, row.Attempts);
        Assert.Null(row.TextBody); // D-047: no live token stays in the database.
        Assert.Null(row.HtmlBody);
    }

    [Fact]
    public async Task B013_failed_attempt_is_rescheduled_and_LastError_holds_no_credentials()
    {
        await using var smtp = new FakeSmtpServer { RejectAuthentication = true };
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", smtp.Port, authenticate: true);
        await host.WaitUntilIdleAsync(_t0 + _sweep);

        await host.QueueAsync(Reset());

        await OutboxTestHost.EventuallyAsync(async () => (await database.EmailsAsync()).SingleOrDefault()?.Attempts == 1, () => "first attempt recorded");
        var row = Assert.Single(await database.EmailsAsync());
        Assert.Equal("Pending", row.Status);
        Assert.Equal((_t0 + TimeSpan.FromMinutes(1)).UtcDateTime, row.NextAttemptAt);
        Assert.NotNull(row.TextBody); // Kept for the retry.
        Assert.NotNull(row.LastError);
        Assert.Equal( // N-2: a secret, so type names and the status code only.
            "ServiceDesk.Notifications.Application.EmailDeliveryException <- MailKit.Security.AuthenticationException <- MailKit.Net.Smtp.SmtpCommandException (SMTP status 535)",
            row.LastError);
        Assert.DoesNotContain(EmailTestHost.SmtpPassword, row.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(EmailTestHost.SmtpUser, row.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tok-123", row.LastError, StringComparison.Ordinal);
        Assert.True(row.LastError.Length <= 1000);
        Assert.Empty(smtp.Messages);

        // The retry is logged just after the row is saved.
        await OutboxTestHost.EventuallyAsync(
            () => Task.FromResult(host.Logs.Entries.Any(e => e.Level == LogLevel.Information && e.Message.Contains("retrying at", StringComparison.Ordinal))),
            () => "retry logged");
        var logs = string.Join("\n", host.Logs.Entries.Select(e => e.Message + e.Exception));
        Assert.DoesNotContain(EmailTestHost.SmtpPassword, logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tok-123", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("ada@example.test", logs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D040_sender_is_quiet_when_idle_no_queries_between_sweeps()
    {
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", 1); // Nothing is sent.
        await host.WaitUntilIdleAsync(_t0 + _sweep);
        var afterStartup = host.Commands.Count;
        Assert.Equal(2, afterStartup); // One sender sweep, one retention run.

        host.Time.Advance(_sweep - TimeSpan.FromMilliseconds(1));
        Assert.Equal(afterStartup, host.Commands.Count);

        host.Time.Advance(TimeSpan.FromMilliseconds(1));
        await host.WaitUntilIdleAsync(_t0 + (2 * _sweep));
        Assert.Equal(afterStartup + 1, host.Commands.Count); // The sweep: one query.

        host.Time.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(afterStartup + 1, host.Commands.Count);
    }

    [Fact]
    public async Task D048_retention_nulls_bodies_of_old_sent_and_failed_rows_only_and_keeps_the_rows()
    {
        var now = _t0.UtcDateTime;
        var oldSent = await database.InsertEmailAsync("Sent", now.AddDays(-40), now.AddDays(-40), sentAt: now.AddDays(-31));
        var recentSent = await database.InsertEmailAsync("Sent", now.AddDays(-40), now.AddDays(-40), sentAt: now.AddDays(-29)); // SentAt counts.
        var oldFailed = await database.InsertEmailAsync("Failed", now.AddDays(-31), now.AddDays(-31));
        var recentFailed = await database.InsertEmailAsync("Failed", now.AddDays(-29), now.AddDays(-29)); // CreatedAt counts.
        var oldPending = await database.InsertEmailAsync("Pending", now.AddDays(-40), now.AddYears(1)); // Not due: the sender leaves it alone.

        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", 1);

        await OutboxTestHost.EventuallyAsync(
            async () => (await database.EmailsAsync()).Single(r => r.Id == oldFailed).TextBody is null, () => "old bodies cleared");
        await host.WaitUntilIdleAsync(_t0 + _sweep);
        var rows = (await database.EmailsAsync()).ToDictionary(r => r.Id);
        Assert.Equal(5, rows.Count);
        Assert.All(new[] { oldSent, oldFailed }, id =>
        {
            Assert.Null(rows[id].TextBody);
            Assert.Null(rows[id].HtmlBody);
        });
        Assert.Equal("Sent", rows[oldSent].Status);
        Assert.Equal("Failed", rows[oldFailed].Status);
        Assert.All(new[] { recentSent, recentFailed, oldPending }, id =>
        {
            Assert.Equal("text body", rows[id].TextBody);
            Assert.Equal("<p>html body</p>", rows[id].HtmlBody);
        });
        Assert.Contains(host.Logs.Entries, e => e.Message == "Email retention nulled the bodies of 2 sent or failed message(s).");
    }

    [Fact]
    public async Task N2_a_server_reply_quoting_the_body_never_reaches_LastError_of_an_auth_email()
    {
        await using var smtp = new FakeSmtpServer { RejectDataQuotingBody = true };
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", smtp.Port);
        await host.WaitUntilIdleAsync(_t0 + _sweep);

        await host.QueueAsync(Reset());

        await OutboxTestHost.EventuallyAsync(async () => (await database.EmailsAsync()).SingleOrDefault()?.Attempts == 1, () => "first attempt recorded");
        var row = Assert.Single(await database.EmailsAsync());
        Assert.Equal("ServiceDesk.Notifications.Application.EmailDeliveryException <- MailKit.Net.Smtp.SmtpCommandException (SMTP status 554)", row.LastError);
        Assert.DoesNotContain("tok-123", row.LastError, StringComparison.Ordinal);
        Assert.Equal("Pending", row.Status);
    }

    [Fact]
    public async Task N1_a_pending_row_without_a_body_ends_failed_and_the_next_email_still_sends()
    {
        var now = _t0.UtcDateTime;
        var poison = await database.InsertEmailAsync("Pending", now.AddMinutes(-2), now.AddMinutes(-2), containsSecret: true, withBody: false);
        await using var smtp = new FakeSmtpServer();
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, "127.0.0.1", smtp.Port);
        await host.WaitUntilIdleAsync(_t0 + _sweep);

        await host.QueueAsync(Reset());

        await OutboxTestHost.EventuallyAsync(async () => (await database.EmailsAsync()).All(r => r.Status != "Pending"), () => "queue drained");
        var rows = (await database.EmailsAsync()).ToDictionary(r => r.Id);
        Assert.Equal("Failed", rows[poison].Status);
        Assert.Equal("The email has no body.", rows[poison].LastError);
        Assert.Equal("Sent", Assert.Single(rows.Values, r => r.Id != poison).Status);
        Assert.Single(smtp.Messages);
    }

    /// <summary>
    /// Opt-in against a real Mailpit (B-013 AC 8): set <c>SERVICEDESK_TEST_MAILPIT=localhost:1025</c> and run Mailpit.
    /// Skipped otherwise (Mailpit is not in CI).
    /// </summary>
    [Fact]
    public async Task B013_Mailpit_receives_a_queued_email_when_configured()
    {
        var mailpit = Environment.GetEnvironmentVariable("SERVICEDESK_TEST_MAILPIT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(mailpit), "Set SERVICEDESK_TEST_MAILPIT=host:port to run against Mailpit.");
        var (hostName, port) = (mailpit!.Split(':')[0], int.Parse(mailpit.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture));
        await using var host = await EmailTestHost.StartAsync(database.ConnectionString, hostName, port);

        await host.QueueAsync(Reset(to: $"b013-{Guid.NewGuid():N}@example.test"));

        await OutboxTestHost.EventuallyAsync(async () => (await database.EmailsAsync()).SingleOrDefault()?.Status == "Sent", () => "email sent to Mailpit");
    }
}
