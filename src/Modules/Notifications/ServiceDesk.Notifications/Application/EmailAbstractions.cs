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
    /// Adds and saves the messages of one source event, skipping any (event, template, address) already queued, so a
    /// redelivered event queues nothing twice (DATABASE §6, ARCHITECTURE §3.3).
    /// </summary>
    /// <returns>How many messages were added.</returns>
    Task<int> AddForEventAsync(Guid sourceEventId, IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken);

    /// <summary>Up to <paramref name="max"/> pending messages due at <paramref name="now"/>, oldest due first, tracked for update.</summary>
    Task<IReadOnlyList<EmailMessage>> GetDueAsync(DateTime now, int max, CancellationToken cancellationToken);

    /// <summary>Saves changes to messages returned by <see cref="GetDueAsync"/>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Nulls the bodies of <c>Sent</c> messages sent before <paramref name="sentBefore"/>; keeps the rows.</summary>
    /// <returns>How many rows were changed.</returns>
    Task<int> ClearSentBodiesAsync(DateTime sentBefore, CancellationToken cancellationToken);
}

/// <summary>In-process wake-up for the email sender (D-040). Holds at most one pending signal, so none is lost.</summary>
internal sealed class EmailSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Raise() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(CancellationToken cancellationToken) => await _channel.Reader.ReadAsync(cancellationToken);
}
