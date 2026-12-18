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
/// </summary>
internal sealed class EmailQueue(IEmailStore store, EmailSignal signal, TimeProvider time) : IAuthEmailSender
{
    public async Task QueueAsync(AuthEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        if (!Enum.IsDefined(email.Kind))
        {
            throw new ArgumentException("Unknown auth email kind.", nameof(email));
        }

        var message = EmailMessage.Create(
            email.Kind.ToString(), email.ToAddress, email.Subject, email.TextBody, email.HtmlBody, containsSecret: true, sourceEventId: null, time);
        await store.AddAsync([message], cancellationToken);
        signal.Raise();
    }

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
