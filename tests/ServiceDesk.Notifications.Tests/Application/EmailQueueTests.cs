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
    private readonly EmailQueue _queue;

    public EmailQueueTests() => _queue = new EmailQueue(_store, _signal, new ManualTimeProvider(_t0));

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
}
