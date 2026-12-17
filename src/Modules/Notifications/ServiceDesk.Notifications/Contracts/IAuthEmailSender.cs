namespace ServiceDesk.Notifications.Contracts;

/// <summary>
/// The one direct Notifications contract (D-047, ARCHITECTURE §2.2): Identity queues a transactional auth email
/// (verification, password reset, invitation) here instead of publishing an event, so a one-time token is never
/// stored in an outbox row. Ticket emails still arrive only as integration events.
/// <para>
/// <see cref="QueueAsync"/> stores the message in <c>notifications.EmailMessages</c>, wakes the email sender and
/// returns; it does not wait for SMTP. A message flagged <see cref="AuthEmail.ContainsSecret"/> has its bodies
/// nulled right after it is sent, and after its final failed attempt (DATABASE §6).
/// </para>
/// <para>
/// The message is committed in the Notifications database on its own, not in the caller's transaction: call it
/// after the token has been committed. Scoped (it uses the module's DbContext).
/// </para>
/// </summary>
public interface IAuthEmailSender
{
    /// <exception cref="ArgumentException">An address, subject or body is missing, too long or malformed.</exception>
    Task QueueAsync(AuthEmail email, CancellationToken cancellationToken);
}

/// <summary>The kinds of auth email; the name is stored as the message's <c>Template</c>.</summary>
public enum AuthEmailKind
{
    EmailVerification,
    PasswordReset,
    Invitation,
}

/// <summary>
/// An auth email whose content is already rendered (for example with <see cref="EmailTemplate"/>).
/// <see cref="ToString"/> never prints the bodies, which carry the token.
/// </summary>
/// <param name="ToAddress">The recipient, at most 256 characters.</param>
/// <param name="Kind">Stored as the template name.</param>
/// <param name="Subject">Plain text, at most 200 characters, one line.</param>
/// <param name="TextBody">The plain-text body.</param>
/// <param name="HtmlBody">The HTML body; every inserted value must already be HTML-encoded.</param>
/// <param name="ContainsSecret">
/// The bodies hold a secret (a token link): they are nulled right after sending and after the final failure.
/// True for every auth email that carries a token.
/// </param>
public sealed record AuthEmail(
    string ToAddress,
    AuthEmailKind Kind,
    string Subject,
    string TextBody,
    string HtmlBody,
    bool ContainsSecret = true)
{
    /// <summary>An auth email from content rendered by <see cref="EmailTemplate.Render"/>.</summary>
    public static AuthEmail From(string toAddress, AuthEmailKind kind, RenderedEmail content, bool containsSecret = true)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new AuthEmail(toAddress, kind, content.Subject, content.TextBody, content.HtmlBody, containsSecret);
    }

    public override string ToString() => $"AuthEmail {{ Kind = {Kind}, ContainsSecret = {ContainsSecret} }}";
}
