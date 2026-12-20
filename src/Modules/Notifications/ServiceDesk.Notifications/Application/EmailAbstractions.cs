using System.Threading.Channels;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Application;

/// <summary>
/// The SMTP transport (TESTING §3: tests use a fake one). Sends one message or throws. An exception message may be
/// stored as <c>LastError</c> after <see cref="SmtpErrorText"/> scrubs it, so an implementation never puts a body in it.
/// Singleton.
/// </summary>
internal interface IEmailTransport
{
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}

/// <summary>
/// A transport failure, classified so the sender never needs the SMTP library's types. A transport wraps every
/// failure in it (the original is the inner exception).
/// </summary>
internal sealed class EmailDeliveryException : Exception
{
    public EmailDeliveryException()
    {
    }

    public EmailDeliveryException(string message)
        : base(message)
    {
    }

    public EmailDeliveryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// The server or the configuration is the problem (connect, TLS, authentication, timeout, a dropped connection),
    /// not this message: the sender ends the cycle instead of trying the rest of the batch (S-2).
    /// </summary>
    public bool ConnectionFailed { get; init; }

    /// <summary>The SMTP reply code, when the server rejected a command (e.g. 550).</summary>
    public int? SmtpStatusCode { get; init; }
}

/// <summary>One message for the transport. <see cref="ToString"/> never prints the bodies.</summary>
internal sealed class OutgoingEmail(string toAddress, string subject, string textBody, string htmlBody)
{
    public string ToAddress { get; } = toAddress;

    public string Subject { get; } = subject;

    public string TextBody { get; } = textBody;

    public string HtmlBody { get; } = htmlBody;

    public override string ToString() => nameof(OutgoingEmail);
}

/// <summary>Persistence for <see cref="EmailMessage"/>s. Scoped: one unit of work per scope.</summary>
internal interface IEmailStore
{
    /// <summary>Adds and saves the messages.</summary>
    Task AddAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken);

    /// <summary>
    /// Adds and saves <paramref name="message"/> unless its recipient already has <paramref name="limit"/> messages
    /// with one of <paramref name="cappedTemplates"/> created at or after <paramref name="since"/> (D-055). The address
    /// is compared case-insensitively. Check and insert are atomic per address: concurrent calls for one address never
    /// get past the limit together.
    /// </summary>
    /// <returns><see langword="false"/> when the limit was reached and nothing was added.</returns>
    Task<bool> AddWithinLimitAsync(
        EmailMessage message, IReadOnlyCollection<string> cappedTemplates, int limit, DateTime since, CancellationToken cancellationToken);

    /// <summary>
    /// Adds and saves the messages of one source event, skipping any (event, template, address) already queued, so a
    /// redelivered event queues nothing twice (DATABASE §6, ARCHITECTURE §3.3).
    /// </summary>
    /// <returns>How many messages were added.</returns>
    Task<int> AddForEventAsync(Guid sourceEventId, IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="max"/> pending messages due at <paramref name="now"/>, tracked for update: secrets (auth
    /// emails) first, so they never wait behind a ticket backlog (S-2), then the oldest due first.
    /// </summary>
    Task<IReadOnlyList<EmailMessage>> GetDueAsync(DateTime now, int max, CancellationToken cancellationToken);

    /// <summary>Saves changes to messages returned by <see cref="GetDueAsync"/>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Nulls the bodies of <c>Sent</c> messages sent before <paramref name="cutoff"/> and of <c>Failed</c> messages
    /// created before it (D-048); keeps the rows. <c>Pending</c> messages are never touched.
    /// </summary>
    /// <returns>How many rows were changed.</returns>
    Task<int> ClearOldBodiesAsync(DateTime cutoff, CancellationToken cancellationToken);
}

/// <summary>In-process wake-up for the email sender (D-040). Holds at most one pending signal, so none is lost.</summary>
internal sealed class EmailSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Raise() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(CancellationToken cancellationToken) => await _channel.Reader.ReadAsync(cancellationToken);
}
