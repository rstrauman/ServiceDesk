using Microsoft.Extensions.Logging;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Tests.Fakes;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>Security-review fixes to the sender (B-013 round 1): S-2 fail fast and priority, N-1 poison rows, N-2 secret errors, note 8.</summary>
public sealed class EmailSenderHardeningTests
{
    private static readonly DateTimeOffset _t0 = SenderHarness.Start;
    private static readonly TimeSpan _sweep = SenderHarness.Sweep;

    [Fact]
    public async Task S2_a_connection_failure_ends_the_cycle_after_one_attempt_and_leaves_the_rest_untouched()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new EmailDeliveryException("SMTP delivery failed.", new TimeoutException()) { ConnectionFailed = true };
        await harness.QueueEventAsync("a@example.test");
        await harness.QueueEventAsync("b@example.test");
        await harness.QueueEventAsync("c@example.test");

        await harness.StartAsync();

        // Startup cycle and the leftover queueing signal: two cycles, each stops at its first message.
        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1));
        Assert.Equal(2, harness.Transport.Attempts);
        var messages = harness.Store.Messages;
        Assert.Equal([1, 1, 0], messages.Select(m => m.Attempts));
        Assert.Equal(_t0.UtcDateTime, messages[2].NextAttemptAt);
        Assert.Null(messages[2].LastError);
    }

    [Fact]
    public async Task S2_one_cycle_makes_exactly_one_attempt_when_the_server_is_unreachable()
    {
        await using var harness = new SenderHarness();
        await harness.StartAsync();
        await harness.WaitUntilIdleAsync(1, _t0 + _sweep);
        harness.Transport.Failure = () => new EmailDeliveryException("SMTP delivery failed.", new IOException()) { ConnectionFailed = true };

        // Queue three while the sender is idle, without signalling, then wake it once.
        string[] recipients = ["a@example.test", "b@example.test", "c@example.test"];
        var drafts = recipients
            .Select(to => EmailMessage.Create("AgentReplied", to, "s", "t", "h", false, Guid.CreateVersion7(), harness.Time))
            .ToList();
        await harness.Store.AddAsync(drafts, TestContext.Current.CancellationToken);
        harness.Signal.Raise();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1));
        Assert.Equal(1, harness.Transport.Attempts);
        Assert.Equal(1, harness.Store.Messages.Sum(m => m.Attempts));
        Assert.Equal(2, harness.Store.Messages.Count(m => m.Attempts == 0 && m.LastError is null && m.Status == EmailStatus.Pending));
    }

    [Fact]
    public async Task S2_a_message_level_failure_does_not_stop_the_rest_of_the_batch()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new EmailDeliveryException("SMTP delivery failed.", new InvalidOperationException("550")) { SmtpStatusCode = 550 };
        await harness.QueueEventAsync("a@example.test");
        await harness.QueueEventAsync("b@example.test");

        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1));
        Assert.All(harness.Store.Messages, m => Assert.Equal(1, m.Attempts));
    }

    [Fact]
    public async Task S2_auth_emails_are_sent_before_an_older_ticket_backlog()
    {
        await using var harness = new SenderHarness();
        await harness.QueueEventAsync("ticket1@example.test");
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.QueueEventAsync("ticket2@example.test");
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        await harness.QueueAuthAsync("auth@example.test");

        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, harness.Time.GetUtcNow() + _sweep);
        Assert.Equal(["auth@example.test", "ticket1@example.test", "ticket2@example.test"], harness.Transport.Sent.Select(e => e.ToAddress));
    }

    [Fact]
    public async Task N1_a_pending_row_without_a_body_is_marked_failed_and_the_next_message_still_sends()
    {
        await using var harness = new SenderHarness();
        var poison = EmailMessage.Create("PasswordReset", "poison@example.test", "s", "t", "h", true, null, harness.Time);
        poison.ClearBodies(); // As if edited by hand.
        await harness.Store.AddAsync([poison], TestContext.Current.CancellationToken);
        await harness.QueueEventAsync("next@example.test");

        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + _sweep);
        Assert.Equal(EmailStatus.Failed, poison.Status);
        Assert.Equal(1, poison.Attempts);
        Assert.Equal("The email has no body.", poison.LastError);
        Assert.Equal("next@example.test", Assert.Single(harness.Transport.Sent).ToAddress);
        Assert.Equal(1, harness.Transport.Attempts); // The poison row never reached SMTP.
        Assert.Single(harness.Logger.Lines, l => l.Level == LogLevel.Warning && l.Message.Contains("has no body", StringComparison.Ordinal));
    }

    [Fact]
    public async Task N2_a_secret_row_keeps_type_names_and_the_SMTP_status_only_never_the_server_reply()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new EmailDeliveryException(
            "SMTP delivery failed.", new InvalidOperationException("550 5.7.1 Message rejected: text token-123 https://sd.example.test/r?token=token-123"))
        {
            SmtpStatusCode = 550,
        };
        await harness.QueueAuthAsync();

        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1));
        Assert.Equal(
            "ServiceDesk.Notifications.Application.EmailDeliveryException <- System.InvalidOperationException (SMTP status 550)",
            harness.Single().LastError);
    }

    [Fact]
    public async Task N2_an_ordinary_row_keeps_the_scrubbed_server_reply()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new EmailDeliveryException("SMTP delivery failed.", new InvalidOperationException("550 mailbox unavailable")) { SmtpStatusCode = 550 };
        await harness.QueueEventAsync();

        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1));
        Assert.Contains("550 mailbox unavailable", harness.Single().LastError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    [InlineData("Development", false)]
    public async Task Note8_jobs_disabled_outside_development_logs_a_warning(string environment, bool warns)
    {
        await using var harness = new SenderHarness(new EmailOptions { JobsEnabled = false }, environment);

        await harness.StartAsync();
        await harness.Sender.ExecuteTask!;

        var warnings = harness.Logger.Lines.Where(l => l.Level == LogLevel.Warning).ToList();
        if (warns)
        {
            Assert.Contains($"Email:JobsEnabled is false in {environment}", Assert.Single(warnings).Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(warnings);
        }

        Assert.Equal(0, harness.Store.Calls);
    }
}
