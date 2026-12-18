using System.Net.Mail;
using System.Text;

namespace ServiceDesk.Notifications.Domain;

internal enum EmailStatus
{
    Pending,
    Sent,
    Failed,
}

/// <summary>
/// A queued outbound email (<c>notifications.EmailMessages</c>, DATABASE §6). Rendered at queue time, then
/// <see cref="EmailStatus.Pending"/> until it is sent or has used up its attempts.
/// <list type="bullet">
/// <item>Every delivery attempt counts in <see cref="Attempts"/>, the successful one included.</item>
/// <item>A failed attempt is retried at <see cref="NextAttemptAt"/> (<see cref="EmailRetrySchedule"/>) until the
/// maximum number of attempts, after which the message is <see cref="EmailStatus.Failed"/>.</item>
/// <item>A message that <see cref="ContainsSecret"/> (an auth email with a token link, D-047) loses its bodies as soon
/// as it is sent or finally fails, so a live token is never kept in the database.</item>
/// </list>
/// </summary>
internal sealed class EmailMessage
{
    public const int TemplateMaxLength = 50;
    public const int ToAddressMaxLength = 256;
    public const int SubjectMaxLength = 200;
    public const int LastErrorMaxLength = 1000;

    /// <summary>The unique filtered index that makes event handlers idempotent (DATABASE §6).</summary>
    public const string SourceEventDedupeIndex = "UX_EmailMessages_SourceEventId_Template_ToAddress";

    // For EF Core materialization.
    private EmailMessage()
    {
        Template = ToAddress = Subject = null!;
    }

    private EmailMessage(
        string template, string toAddress, string subject, string textBody, string htmlBody, bool containsSecret, Guid? sourceEventId, DateTime now)
    {
        Template = template;
        ToAddress = toAddress;
        Subject = subject;
        TextBody = textBody;
        HtmlBody = htmlBody;
        ContainsSecret = containsSecret;
        SourceEventId = sourceEventId;
        Status = EmailStatus.Pending;
        CreatedAt = now;
        NextAttemptAt = now;
    }

    public long Id { get; private set; }

    public string Template { get; private set; }

    public string ToAddress { get; private set; }

    public string Subject { get; private set; }

    /// <summary><see langword="null"/> once cleared: after sending a secret, or by retention.</summary>
    public string? TextBody { get; private set; }

    /// <inheritdoc cref="TextBody"/>
    public string? HtmlBody { get; private set; }

    public EmailStatus Status { get; private set; }

    public int Attempts { get; private set; }

    /// <summary>When a <see cref="EmailStatus.Pending"/> message is next due. Starts at <see cref="CreatedAt"/>.</summary>
    public DateTime NextAttemptAt { get; private set; }

    /// <summary>The last failure, already scrubbed of credentials by the caller and truncated to 1000 characters.</summary>
    public string? LastError { get; private set; }

    /// <summary>The outbox event that caused the email; <see langword="null"/> for auth emails.</summary>
    public Guid? SourceEventId { get; private set; }

    /// <summary>The bodies hold a secret, such as a one-time token link (D-047).</summary>
    public bool ContainsSecret { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? SentAt { get; private set; }

    /// <exception cref="ArgumentException">A value is missing, too long or malformed.</exception>
    public static EmailMessage Create(
        string template,
        string toAddress,
        string subject,
        string textBody,
        string htmlBody,
        bool containsSecret,
        Guid? sourceEventId,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentException.ThrowIfNullOrWhiteSpace(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(textBody);
        ArgumentException.ThrowIfNullOrWhiteSpace(htmlBody);
        if (template.Length > TemplateMaxLength || !Ascii.IsValid(template))
        {
            throw new ArgumentException($"A template name is ASCII and at most {TemplateMaxLength} characters.", nameof(template));
        }

        if (sourceEventId == Guid.Empty)
        {
            throw new ArgumentException("A source event ID can't be empty.", nameof(sourceEventId));
        }

        return new EmailMessage(
            template,
            Address(toAddress, nameof(toAddress)),
            SingleLine(subject, SubjectMaxLength, nameof(subject)),
            textBody,
            htmlBody,
            containsSecret,
            sourceEventId,
            time.GetUtcNow().UtcDateTime);
    }

    /// <summary>Records a successful delivery. A secret's bodies are nulled at once.</summary>
    public void MarkSent(DateTime now)
    {
        EnsurePending();
        Attempts++;
        Status = EmailStatus.Sent;
        SentAt = now;
        if (ContainsSecret)
        {
            ClearBodies();
        }
    }

    /// <summary>
    /// Records a failed delivery: schedules the next attempt, or marks the message <see cref="EmailStatus.Failed"/>
    /// once <paramref name="maxAttempts"/> are used (and then nulls a secret's bodies).
    /// </summary>
    /// <returns><see langword="true"/> when the message has now finally failed.</returns>
    public bool RecordFailedAttempt(string error, DateTime now, EmailRetrySchedule schedule, int maxAttempts)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        EnsurePending();
        Attempts++;
        LastError = Truncate(string.IsNullOrWhiteSpace(error) ? "Unknown error" : error, LastErrorMaxLength);
        if (Attempts >= maxAttempts)
        {
            Status = EmailStatus.Failed;
            if (ContainsSecret)
            {
                ClearBodies();
            }

            return true;
        }

        NextAttemptAt = now + schedule.DelayAfter(Attempts);
        return false;
    }

    /// <summary>
    /// Marks a pending message <see cref="EmailStatus.Failed"/> at once, without another attempt: for a row that can't
    /// be sent at all (e.g. it has no body), so it can't stall the queue (N-1). Counts as an attempt.
    /// </summary>
    public void MarkUndeliverable(string error)
    {
        if (Status != EmailStatus.Pending)
        {
            throw new InvalidOperationException($"Only a pending email can be attempted; this one is {Status}.");
        }

        Attempts++;
        LastError = Truncate(string.IsNullOrWhiteSpace(error) ? "Undeliverable" : error, LastErrorMaxLength);
        Status = EmailStatus.Failed;
        if (ContainsSecret)
        {
            ClearBodies();
        }
    }

    /// <summary>Drops the bodies and keeps the row as a delivery record (DATABASE §6 retention).</summary>
    public void ClearBodies()
    {
        TextBody = null;
        HtmlBody = null;
    }

    internal static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    private void EnsurePending()
    {
        if (Status != EmailStatus.Pending)
        {
            throw new InvalidOperationException($"Only a pending email can be attempted; this one is {Status}.");
        }

        if (TextBody is null || HtmlBody is null)
        {
            throw new InvalidOperationException("The email has no body.");
        }
    }

    private static string Address(string? value, string parameterName)
    {
        var address = SingleLine(value, ToAddressMaxLength, parameterName);
        return MailAddress.TryCreate(address, out var parsed) && string.Equals(parsed.Address, address, StringComparison.Ordinal)
            ? address
            : throw new ArgumentException("The recipient is not a single plain email address.", parameterName);
    }

    private static string SingleLine(string? value, int maxLength, string parameterName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("A value is required.", parameterName);
        }

        if (trimmed.AsSpan().ContainsAny('\r', '\n'))
        {
            throw new ArgumentException("Line breaks are not allowed.", parameterName);
        }

        return trimmed.Length <= maxLength
            ? trimmed
            : throw new ArgumentException($"At most {maxLength} characters are allowed.", parameterName);
    }
}

/// <summary>The delay before each retry (B-013 default: 1 min, 5 min, 15 min, 1 h, 4 h, 12 h). The last delay repeats.</summary>
internal sealed class EmailRetrySchedule
{
    public static readonly EmailRetrySchedule Default = new(
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(4),
        TimeSpan.FromHours(12),
    ]);

    private readonly TimeSpan[] _delays;

    public EmailRetrySchedule(IReadOnlyCollection<TimeSpan> delays)
    {
        ArgumentNullException.ThrowIfNull(delays);
        if (delays.Count == 0 || delays.Any(d => d <= TimeSpan.Zero))
        {
            throw new ArgumentException("A retry schedule needs at least one positive delay.", nameof(delays));
        }

        _delays = [.. delays];
    }

    public IReadOnlyList<TimeSpan> Delays => _delays;

    /// <summary>The wait after the <paramref name="failedAttempts"/>-th failed attempt (1-based).</summary>
    public TimeSpan DelayAfter(int failedAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(failedAttempts, 1);
        return _delays[Math.Min(failedAttempts, _delays.Length) - 1];
    }
}
