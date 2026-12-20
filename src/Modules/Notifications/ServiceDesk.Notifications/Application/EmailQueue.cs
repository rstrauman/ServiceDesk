using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Application;

/// <summary>An email an integration-event handler wants to queue: the recipient and the rendered content.</summary>
internal sealed record EmailDraft(string ToAddress, RenderedEmail Content)
{
    public override string ToString() => $"EmailDraft {{ Template = {Content.Template} }}";
}

/// <summary>
/// Queues emails and wakes the sender. Two entry points:
/// <list type="bullet">
/// <item><see cref="QueueAsync"/>, the <see cref="IAuthEmailSender"/> contract Identity calls directly (D-047). Auth
/// emails always carry a secret, so they are always stored with <c>ContainsSecret</c> (S-1).</item>
/// <item><see cref="QueueForEventAsync"/>, for this module's integration-event handlers (ticket emails, M3/M4).
/// It is idempotent per (event, template, address), so an at-least-once redelivery queues nothing twice.</item>
/// </list>
/// The sender is woken only after the rows are saved. Scoped.
/// <para>
/// D-055: self-service auth emails (<see cref="AuthEmailLimit.CappedKinds"/>) are capped per recipient address,
/// counted from the stored queue so the cap holds across restarts. Over the cap the email is silently not queued (one
/// Information log line, without the address); the caller can't tell, so its response stays the same. The remaining
/// database difference: a capped send runs the lock and count but no INSERT.
/// </para>
/// </summary>
internal sealed partial class EmailQueue(IEmailStore store, EmailSignal signal, TimeProvider time, ILogger<EmailQueue>? logger = null) : IAuthEmailSender
{
    private readonly ILogger _logger = logger ?? NullLogger<EmailQueue>.Instance;

    public async Task QueueAsync(AuthEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        if (!Enum.IsDefined(email.Kind))
        {
            throw new ArgumentException("Unknown auth email kind.", nameof(email));
        }

        var message = EmailMessage.Create(
            email.Kind.ToString(), email.ToAddress, email.Subject, email.TextBody, email.HtmlBody, containsSecret: true, sourceEventId: null, time);
        if (AuthEmailLimit.CappedKinds.Contains(email.Kind))
        {
            var since = time.GetUtcNow().UtcDateTime - AuthEmailLimit.Window;
            bool added;
            try
            {
                added = await store.AddWithinLimitAsync(message, AuthEmailLimit.CappedTemplates, AuthEmailLimit.MaxPerWindow, since, cancellationToken);
            }
            catch (TimeoutException)
            {
                // The per-address lock wasn't granted (a flood on one address): treated as capped, so the caller's
                // response stays the same.
                LogLockTimeout(_logger, email.Kind);
                return;
            }

            if (!added)
            {
                LogCapped(_logger, email.Kind, AuthEmailLimit.MaxPerWindow);
                return;
            }
        }
        else
        {
            await store.AddAsync([message], cancellationToken);
        }

        signal.Raise();
    }

    [LoggerMessage(1, LogLevel.Information, "A {Kind} email was not queued: its recipient already has {Limit} self-service auth emails in the last hour (D-055).")]
    private static partial void LogCapped(ILogger logger, AuthEmailKind kind, int limit);

    [LoggerMessage(2, LogLevel.Warning, "A {Kind} email was not queued: the per-address limit lock timed out (D-055).")]
    private static partial void LogLockTimeout(ILogger logger, AuthEmailKind kind);

    /// <summary>Queues the drafts for <paramref name="sourceEventId"/>; drafts already queued for that event are skipped silently.</summary>
    /// <returns>How many emails were queued.</returns>
    public async Task<int> QueueForEventAsync(Guid sourceEventId, IReadOnlyCollection<EmailDraft> drafts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        if (sourceEventId == Guid.Empty)
        {
            throw new ArgumentException("A source event ID is required.", nameof(sourceEventId));
        }

        if (drafts.Count == 0)
        {
            return 0;
        }

        var messages = drafts
            .Select(d => EmailMessage.Create(
                d.Content.Template, d.ToAddress, d.Content.Subject, d.Content.TextBody, d.Content.HtmlBody, containsSecret: false, sourceEventId, time))
            .ToList();
        var added = await store.AddForEventAsync(sourceEventId, messages, cancellationToken);
        if (added > 0)
        {
            signal.Raise();
        }

        return added;
    }
}
