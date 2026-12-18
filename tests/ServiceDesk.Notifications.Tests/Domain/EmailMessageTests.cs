using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Tests.Fakes;

namespace ServiceDesk.Notifications.Tests.Domain;

/// <summary>B-013 AC 2 and AC 5: the email lifecycle, backoff and secret handling (DATABASE §6, D-047).</summary>
public sealed class EmailMessageTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTime _now = _t0.UtcDateTime;

    internal static EmailMessage Message(bool secret = false, Guid? sourceEventId = null, string to = "ada@example.test") =>
        EmailMessage.Create("PasswordReset", to, "Reset your password", "text body", "<p>html body</p>", secret, sourceEventId, new ManualTimeProvider(_t0));

    [Fact]
    public void Create_new_message_is_pending_and_due_at_once()
    {
        var message = Message();

        Assert.Equal(EmailStatus.Pending, message.Status);
        Assert.Equal(0, message.Attempts);
        Assert.Equal(_now, message.CreatedAt);
        Assert.Equal(_now, message.NextAttemptAt);
        Assert.Equal(DateTimeKind.Utc, message.CreatedAt.Kind);
        Assert.Null(message.SentAt);
        Assert.Null(message.LastError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-address")]
    [InlineData("Ada <ada@example.test>")]
    [InlineData("ada@example.test, bob@example.test")]
    [InlineData("ada@example.test\r\nBcc: eve@example.test")]
    public void Create_rejects_anything_but_one_plain_address(string to) =>
        Assert.Throws<ArgumentException>(() => Message(to: to));

    [Fact]
    public void Create_rejects_header_injection_long_values_and_an_empty_event_id()
    {
        var time = new ManualTimeProvider(_t0);
        Assert.Throws<ArgumentException>(() => EmailMessage.Create("T", "a@example.test", "Hi\r\nBcc: eve@example.test", "t", "h", false, null, time));
        Assert.Throws<ArgumentException>(() => EmailMessage.Create("T", "a@example.test", new string('s', 201), "t", "h", false, null, time));
        Assert.Throws<ArgumentException>(() => EmailMessage.Create(new string('T', 51), "a@example.test", "Hi", "t", "h", false, null, time));
        Assert.Throws<ArgumentException>(() => EmailMessage.Create("Tëmplate", "a@example.test", "Hi", "t", "h", false, null, time));
        Assert.Throws<ArgumentException>(() => EmailMessage.Create("T", "a@example.test", "Hi", "t", "h", false, Guid.Empty, time));
        Assert.Throws<ArgumentException>(() => EmailMessage.Create("T", "a@example.test", "Hi", " ", "h", false, null, time));
    }

    [Fact]
    public void MarkSent_keeps_ordinary_bodies()
    {
        var message = Message(secret: false);

        message.MarkSent(_now.AddSeconds(3));

        Assert.Equal(EmailStatus.Sent, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(_now.AddSeconds(3), message.SentAt);
        Assert.Equal("text body", message.TextBody);
        Assert.Equal("<p>html body</p>", message.HtmlBody);
    }

    [Fact]
    public void D047_MarkSent_nulls_secret_bodies_immediately()
    {
        var message = Message(secret: true);

        message.MarkSent(_now);

        Assert.Equal(EmailStatus.Sent, message.Status);
        Assert.Null(message.TextBody);
        Assert.Null(message.HtmlBody);
    }

    [Fact]
    public void RecordFailedAttempt_follows_the_default_backoff_then_fails_after_six_attempts()
    {
        var message = Message();
        var now = _now;
        TimeSpan[] expected = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(4)];

        foreach (var delay in expected)
        {
            Assert.False(message.RecordFailedAttempt("boom", now, EmailRetrySchedule.Default, maxAttempts: 6));
            Assert.Equal(EmailStatus.Pending, message.Status);
            Assert.Equal(now + delay, message.NextAttemptAt);
            now = message.NextAttemptAt;
        }

        Assert.True(message.RecordFailedAttempt("boom", now, EmailRetrySchedule.Default, maxAttempts: 6));
        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.Equal(6, message.Attempts);
        Assert.Equal("boom", message.LastError);
        Assert.Throws<InvalidOperationException>(() => message.RecordFailedAttempt("again", now, EmailRetrySchedule.Default, 6));
        Assert.Throws<InvalidOperationException>(() => message.MarkSent(now));
    }

    [Fact]
    public void D047_secret_bodies_survive_retries_and_are_nulled_after_the_final_failure()
    {
        var message = Message(secret: true);

        Assert.False(message.RecordFailedAttempt("first", _now, EmailRetrySchedule.Default, maxAttempts: 2));
        Assert.NotNull(message.TextBody); // Still needed for the retry.
        Assert.NotNull(message.HtmlBody);

        Assert.True(message.RecordFailedAttempt("second", _now.AddMinutes(1), EmailRetrySchedule.Default, maxAttempts: 2));
        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.Null(message.TextBody);
        Assert.Null(message.HtmlBody);
    }

    [Fact]
    public void Ordinary_bodies_are_kept_after_the_final_failure()
    {
        var message = Message(secret: false);

        message.RecordFailedAttempt("only", _now, EmailRetrySchedule.Default, maxAttempts: 1);

        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.NotNull(message.TextBody);
    }

    [Fact]
    public void N1_MarkUndeliverable_fails_a_bodyless_pending_message_at_once_and_drops_secret_bodies()
    {
        var bodyless = Message(secret: true);
        bodyless.ClearBodies();

        bodyless.MarkUndeliverable("The email has no body.");

        Assert.Equal(EmailStatus.Failed, bodyless.Status);
        Assert.Equal(1, bodyless.Attempts);
        Assert.Equal("The email has no body.", bodyless.LastError);
        Assert.Throws<InvalidOperationException>(() => bodyless.MarkUndeliverable("again"));

        var secret = Message(secret: true);
        secret.MarkUndeliverable("x");
        Assert.Null(secret.TextBody);
    }

    [Fact]
    public void RecordFailedAttempt_truncates_LastError_to_1000_characters()
    {
        var message = Message();

        message.RecordFailedAttempt(new string('x', 5000), _now, EmailRetrySchedule.Default, 6);

        Assert.Equal(1000, message.LastError!.Length);
    }

    [Fact]
    public void RetrySchedule_repeats_its_last_delay_and_rejects_non_positive_delays()
    {
        var schedule = new EmailRetrySchedule([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)]);

        Assert.Equal(TimeSpan.FromSeconds(10), schedule.DelayAfter(1));
        Assert.Equal(TimeSpan.FromSeconds(30), schedule.DelayAfter(2));
        Assert.Equal(TimeSpan.FromSeconds(30), schedule.DelayAfter(9));
        Assert.Equal(TimeSpan.FromHours(12), EmailRetrySchedule.Default.DelayAfter(6));
        Assert.Throws<ArgumentException>(() => new EmailRetrySchedule([]));
        Assert.Throws<ArgumentException>(() => new EmailRetrySchedule([TimeSpan.Zero]));
    }
}
