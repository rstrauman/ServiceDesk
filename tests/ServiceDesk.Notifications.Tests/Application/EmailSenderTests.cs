using Microsoft.Extensions.Logging;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>B-013 AC 5 and AC 9: the sender job (D-040 signal plus sweep, retries, secrets, quiet when idle).</summary>
public sealed class EmailSenderTests
{
    private static readonly DateTimeOffset _t0 = SenderHarness.Start;
    private static readonly TimeSpan _sweep = SenderHarness.Sweep;

    [Fact]
    public async Task B013_queued_email_is_sent_at_once_by_the_signal_and_recorded_as_sent()
    {
        await using var harness = new SenderHarness();
        await harness.StartAsync();
        await harness.WaitUntilIdleAsync(1, _t0 + _sweep);

        await harness.QueueEventAsync();

        // The fake clock never moves, so only the signal can have woken the sender.
        await harness.WaitUntilIdleAsync(2, _t0 + _sweep);
        var sent = Assert.Single(harness.Transport.Sent);
        Assert.Equal("ada@example.test", sent.ToAddress);
        Assert.Equal("Reset your password", sent.Subject);
        Assert.Equal("text token-123", sent.TextBody);
        Assert.Equal("<p>html token-123</p>", sent.HtmlBody);
        var message = harness.Single();
        Assert.Equal(EmailStatus.Sent, message.Status);
        Assert.Equal(_t0.UtcDateTime, message.SentAt);
        Assert.Equal(1, message.Attempts);
        Assert.Equal("text token-123", message.TextBody); // Not a secret: kept until retention.
        Assert.Equal(_t0, harness.Time.GetUtcNow());
    }

    [Fact]
    public async Task B013_startup_sweep_sends_what_was_queued_before_the_start()
    {
        await using var harness = new SenderHarness();
        await harness.QueueAuthAsync();
        await harness.QueueAuthAsync(to: "bob@example.test");

        await harness.StartAsync();

        // Idle #2: the signal left over from queueing wakes one more (empty) cycle.
        await harness.WaitUntilIdleAsync(2, _t0 + _sweep);
        Assert.Equal(2, harness.Transport.Sent.Count);
        Assert.All(harness.Store.Messages, m => Assert.Equal(EmailStatus.Sent, m.Status));
    }

    [Fact]
    public async Task D047_secret_bodies_are_nulled_right_after_sending()
    {
        await using var harness = new SenderHarness();
        await harness.StartAsync();
        await harness.WaitUntilIdleAsync(1, _t0 + _sweep);

        await harness.QueueAuthAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + _sweep);
        Assert.Single(harness.Transport.Sent);
        var message = harness.Single();
        Assert.Equal(EmailStatus.Sent, message.Status);
        Assert.Null(message.TextBody);
        Assert.Null(message.HtmlBody);
    }

    [Fact]
    public async Task B013_failures_retry_on_the_backoff_schedule_then_fail_with_one_warning_and_null_secret_bodies()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new IOException("connection refused");
        await harness.QueueAuthAsync();
        await harness.StartAsync();

        // Attempt 1 at t0 (startup sweep); retries 1, 5, 15, 60 and 240 minutes after each failure.
        var attemptAt = _t0;
        TimeSpan[] delays = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(4)];
        var nextSweep = _t0 + _sweep;
        var waits = 2; // Idle #1 is cut short by the signal left over from queueing before the start.
        for (var attempt = 1; attempt <= delays.Length; attempt++)
        {
            var retryAt = attemptAt + delays[attempt - 1];
            while (nextSweep < retryAt)
            {
                // Sweeps in between find nothing due: the message is not retried early.
                await harness.WaitUntilIdleAsync(waits, nextSweep);
                harness.Time.Advance(nextSweep - harness.Time.GetUtcNow());
                waits++;
                nextSweep += _sweep;
                Assert.Equal(attempt, harness.Transport.Attempts);
            }

            await harness.WaitUntilIdleAsync(waits, retryAt);
            var message = harness.Single();
            Assert.Equal(attempt, message.Attempts);
            Assert.Equal(EmailStatus.Pending, message.Status);
            Assert.Equal(retryAt.UtcDateTime, message.NextAttemptAt);
            Assert.NotNull(message.TextBody); // Still needed for the retry.

            harness.Time.Advance(retryAt - harness.Time.GetUtcNow());
            waits++;
            if (nextSweep == retryAt)
            {
                nextSweep += _sweep;
            }

            attemptAt = retryAt;
        }

        // The sixth attempt was the last: Failed, bodies gone, back to sweeping only.
        await harness.WaitUntilIdleAsync(waits, nextSweep);
        var failed = harness.Single();
        Assert.Equal(EmailStatus.Failed, failed.Status);
        Assert.Equal(6, failed.Attempts);
        Assert.Equal(6, harness.Transport.Attempts);
        Assert.Null(failed.TextBody);
        Assert.Null(failed.HtmlBody);
        Assert.Equal("System.IO.IOException", failed.LastError); // A secret: type names only (N-2).
        var warning = Assert.Single(harness.Logger.Lines, l => l.Level == LogLevel.Warning);
        Assert.Contains("failed 6 attempts and is marked Failed", warning.Message, StringComparison.Ordinal);
        Assert.Contains("System.IO.IOException", warning.Message, StringComparison.Ordinal);
        Assert.Equal(5, harness.Logger.Lines.Count(l => l.Level == LogLevel.Information));
    }

    [Fact]
    public async Task B013_MaxAttempts_and_retry_delays_are_configurable()
    {
        await using var harness = new SenderHarness(new EmailOptions { MaxAttempts = 2, RetryDelays = [TimeSpan.FromSeconds(30)] });
        harness.Transport.Failure = () => new IOException("down");
        await harness.QueueEventAsync();
        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromSeconds(30)); // #1 was cut short by the queueing signal.
        harness.Time.Advance(TimeSpan.FromSeconds(30));

        await harness.WaitUntilIdleAsync(3, _t0 + _sweep);
        var message = harness.Single();
        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.Equal(2, message.Attempts);
        Assert.NotNull(message.TextBody); // Not a secret.
    }

    [Fact]
    public async Task B013_LastError_and_logs_never_contain_the_password_the_address_or_the_body()
    {
        await using var harness = new SenderHarness();
        harness.Transport.Failure = () => new InvalidOperationException("535 5.7.8 rejected mailer@example.test / Smtp-Pa55-9c1e for ada@example.test");
        await harness.QueueEventAsync(); // Not a secret, so the scrubbed reply text is kept.
        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(2, _t0 + TimeSpan.FromMinutes(1)); // #1 was cut short by the queueing signal.

        var message = harness.Single();
        Assert.NotNull(message.LastError);
        Assert.DoesNotContain("Smtp-Pa55-9c1e", message.LastError, StringComparison.Ordinal);
        Assert.DoesNotContain("mailer@example.test", message.LastError, StringComparison.Ordinal);
        Assert.Contains("535 5.7.8 rejected [redacted] / [redacted]", message.LastError, StringComparison.Ordinal);
        var logs = string.Join("\n", harness.Logger.Lines.Select(l => l.Message + l.Exception));
        Assert.NotEmpty(logs);
        Assert.DoesNotContain("Smtp-Pa55-9c1e", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("ada@example.test", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("token-123", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("535", logs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D040_quiet_when_idle_no_store_calls_between_sweeps()
    {
        await using var harness = new SenderHarness();
        await harness.StartAsync();
        await harness.WaitUntilIdleAsync(1, _t0 + _sweep);
        var calls = harness.Store.Calls;
        Assert.Equal(1, calls); // The startup sweep: one query, nothing due.

        harness.Time.Advance(_sweep - TimeSpan.FromMilliseconds(1));
        await Task.Yield();
        Assert.Equal(calls, harness.Store.Calls);
        Assert.Equal(1, harness.Sender.Waits);

        harness.Time.Advance(TimeSpan.FromMilliseconds(1));
        await harness.WaitUntilIdleAsync(2, _t0 + (2 * _sweep));
        Assert.Equal(calls + 1, harness.Store.Calls); // One sweep, one query.

        harness.Time.Advance(TimeSpan.FromMinutes(3));
        await Task.Yield();
        Assert.Equal(calls + 1, harness.Store.Calls);
    }

    [Fact]
    public async Task A_failing_cycle_is_logged_by_type_only_and_retried_on_the_next_sweep()
    {
        await using var harness = new SenderHarness();
        harness.Store.Failure = new InvalidOperationException("Server=db;Password=hunter2");
        await harness.StartAsync();

        await harness.WaitUntilIdleAsync(1, _t0 + _sweep);
        var error = Assert.Single(harness.Logger.Lines, l => l.Level == LogLevel.Error);
        Assert.Contains("System.InvalidOperationException", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", error.Message, StringComparison.Ordinal);
        Assert.Null(error.Exception);

        harness.Store.Failure = null;
        await harness.QueueAuthAsync();
        await harness.WaitUntilIdleAsync(2, _t0 + _sweep); // The signal from QueueAsync.
        Assert.Single(harness.Transport.Sent);
    }

    [Fact]
    public async Task Jobs_disabled_never_touch_the_store()
    {
        await using var harness = new SenderHarness(new EmailOptions { JobsEnabled = false });
        await harness.QueueAuthAsync();
        var calls = harness.Store.Calls;

        await harness.StartAsync();
        await harness.Sender.ExecuteTask!;

        Assert.Equal(calls, harness.Store.Calls);
        Assert.Empty(harness.Transport.Sent);
    }
}
