using Microsoft.Extensions.Logging;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Tests.Fakes;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>B-013 AC 2 and AC 3: the auth-email contract and idempotent event queueing.</summary>
public sealed class EmailQueueTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeEmailStore _store = new();
    private readonly EmailSignal _signal = new();
    private readonly ManualTimeProvider _time = new(_t0);
    private readonly ListLogger<EmailQueue> _logger = new();
    private readonly EmailQueue _queue;

    public EmailQueueTests() => _queue = new EmailQueue(_store, _signal, _time, _logger);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task D047_auth_email_is_queued_as_a_secret_without_a_source_event_and_wakes_the_sender()
    {
        await _queue.QueueAsync(new AuthEmail("ada@example.test", AuthEmailKind.Invitation, "You're invited", "text", "<p>html</p>"), Ct);

        var message = Assert.Single(_store.Messages);
        Assert.Equal("Invitation", message.Template);
        Assert.True(message.ContainsSecret);
        Assert.Null(message.SourceEventId);
        Assert.Equal(EmailStatus.Pending, message.Status);
        Assert.Equal(_t0.UtcDateTime, message.NextAttemptAt);
        Assert.True(_signal.WaitAsync(Ct).IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Invalid_auth_email_is_rejected_before_anything_is_stored_or_signalled()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _queue.QueueAsync(new AuthEmail("ada@example.test\r\nBcc: eve@example.test", AuthEmailKind.PasswordReset, "s", "t", "h"), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _queue.QueueAsync(new AuthEmail("ada@example.test", (AuthEmailKind)42, "s", "t", "h"), Ct));

        Assert.Empty(_store.Messages);
        Assert.Equal(0, _store.Calls);
        Assert.False(_signal.WaitAsync(Ct).IsCompleted);
    }

    [Fact]
    public async Task B013_redelivered_event_queues_each_email_once_and_only_new_recipients_are_added()
    {
        var eventId = Guid.CreateVersion7();
        var content = new RenderedEmail("AgentReplied", "Re: Printer", "text", "<p>html</p>");

        Assert.Equal(1, await _queue.QueueForEventAsync(eventId, [new EmailDraft("ada@example.test", content)], Ct));
        Assert.True(_signal.WaitAsync(Ct).IsCompletedSuccessfully);

        Assert.Equal(0, await _queue.QueueForEventAsync(eventId, [new EmailDraft("ADA@example.test", content)], Ct));
        Assert.False(_signal.WaitAsync(Ct).IsCompleted); // Nothing new: no wake-up.

        Assert.Equal(1, await _queue.QueueForEventAsync(eventId, [new EmailDraft("ada@example.test", content), new EmailDraft("bob@example.test", content)], Ct));
        Assert.Equal(1, await _queue.QueueForEventAsync(Guid.CreateVersion7(), [new EmailDraft("ada@example.test", content)], Ct));

        Assert.Equal(3, _store.Messages.Count);
        Assert.All(_store.Messages, m => Assert.False(m.ContainsSecret));
        Assert.Equal(2, _store.Messages.Count(m => m.SourceEventId == eventId));
    }

    // --- D-055: at most 3 self-service auth emails per address per rolling hour --------------------------------------

    [Theory]
    [InlineData(AuthEmailKind.VerifyEmail)]
    [InlineData(AuthEmailKind.AccountAlreadyExists)]
    [InlineData(AuthEmailKind.PasswordReset)]
    public async Task D055_a_4th_self_service_email_to_one_address_within_an_hour_is_silently_not_queued(AuthEmailKind kind)
    {
        for (var i = 0; i < 4; i++)
        {
            await _queue.QueueAsync(Auth("ada@example.test", kind), Ct);
            _time.Advance(TimeSpan.FromMinutes(10));
        }

        Assert.Equal(3, _store.Messages.Count);
        var line = Assert.Single(_logger.Lines);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Contains($"A {kind} email was not queued", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ada", line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example.test", line.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task D055_the_kinds_share_one_cap_and_case_does_not_matter()
    {
        await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);
        await _queue.QueueAsync(Auth("ADA@example.test", AuthEmailKind.AccountAlreadyExists), Ct);
        await _queue.QueueAsync(Auth("Ada@Example.Test", AuthEmailKind.PasswordReset), Ct);
        await _queue.QueueAsync(Auth("ada@EXAMPLE.test", AuthEmailKind.VerifyEmail), Ct);

        Assert.Equal(3, _store.Messages.Count);
    }

    [Fact]
    public async Task D055_the_window_rolls_so_an_email_is_queued_again_an_hour_after_the_oldest()
    {
        for (var i = 0; i < 3; i++)
        {
            await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);
        }

        _time.Advance(TimeSpan.FromHours(1) - TimeSpan.FromMilliseconds(1));
        await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);
        Assert.Equal(3, _store.Messages.Count);

        _time.Advance(TimeSpan.FromMilliseconds(2));
        await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);
        Assert.Equal(4, _store.Messages.Count);
    }

    [Fact]
    public async Task D055_the_cap_is_per_address_and_invitations_are_not_capped()
    {
        for (var i = 0; i < 5; i++)
        {
            await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);
            await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.Invitation), Ct);
        }

        await _queue.QueueAsync(Auth("bob@example.test", AuthEmailKind.VerifyEmail), Ct);

        Assert.Equal(3, _store.Messages.Count(m => m.Template == "VerifyEmail" && m.ToAddress == "ada@example.test"));
        Assert.Equal(5, _store.Messages.Count(m => m.Template == "Invitation"));
        Assert.Single(_store.Messages, m => m.ToAddress == "bob@example.test");
    }

    [Fact]
    public async Task D055_a_limit_lock_timeout_is_treated_as_capped_and_logged_as_a_warning_without_the_address()
    {
        _store.Failure = new TimeoutException("The auth-email limit lock was not granted.");

        await _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct);

        Assert.Empty(_store.Messages);
        Assert.False(_signal.WaitAsync(Ct).IsCompleted);
        var line = Assert.Single(_logger.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains("lock timed out", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ada", line.Message, StringComparison.OrdinalIgnoreCase);

        // Any other failure still surfaces.
        _store.Failure = new InvalidOperationException("database down");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _queue.QueueAsync(Auth("ada@example.test", AuthEmailKind.VerifyEmail), Ct));
    }

    [Fact]
    public void D055_only_the_self_service_kinds_are_capped()
    {
        Assert.Equal(["AccountAlreadyExists", "PasswordReset", "VerifyEmail"], AuthEmailLimit.CappedTemplates);
        Assert.Equal(3, AuthEmailLimit.MaxPerWindow);
        Assert.Equal(TimeSpan.FromHours(1), AuthEmailLimit.Window);
        Assert.All(Enum.GetValues<AuthEmailKind>().Where(k => k != AuthEmailKind.Invitation), k => Assert.Contains(k, AuthEmailLimit.CappedKinds));
    }

    private static AuthEmail Auth(string to, AuthEmailKind kind) => new(to, kind, "Subject", "text", "<p>html</p>");
}
