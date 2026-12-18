using System.Text;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Application;

/// <summary>
/// Builds <c>LastError</c> from a delivery failure (DATABASE §6): the exception types and messages, with the SMTP
/// user and password (plain and Base64, as SASL PLAIN/LOGIN send them) replaced by <c>[redacted]</c>, on one line,
/// at most 1000 characters. Never logged; the logs get <see cref="TypeNames"/> only (the D-045 pattern).
/// </summary>
internal static class SmtpErrorText
{
    public const string Redacted = "[redacted]";

    public static string Describe(Exception exception, SmtpOptions smtp)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(smtp);

        var parts = new List<string>();
        for (var e = exception; e is not null; e = e.InnerException)
        {
            parts.Add($"{e.GetType().FullName}: {e.Message}");
        }

        var text = string.Join(" <- ", parts).ReplaceLineEndings(" ");
        foreach (var secret in Secrets(smtp).Where(s => s.Length > 0).OrderByDescending(s => s.Length))
        {
            text = text.Replace(secret, Redacted, StringComparison.OrdinalIgnoreCase);
        }

        return EmailMessage.Truncate(text, EmailMessage.LastErrorMaxLength);
    }

    /// <summary>
    /// <c>LastError</c> for a message that <c>ContainsSecret</c> (N-2): exception type names and the SMTP status code
    /// only. A server reply can quote the message, and with it the token link.
    /// </summary>
    public static string DescribeSecret(Exception exception)
    {
        var text = TypeNames(exception);
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is EmailDeliveryException { SmtpStatusCode: { } code })
            {
                text += $" (SMTP status {code})";
                break;
            }
        }

        return EmailMessage.Truncate(text, EmailMessage.LastErrorMaxLength);
    }

    /// <summary>Exception type names only, for logs: a message may hold an address or a server reply.</summary>
    public static string TypeNames(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var names = new List<string>();
        for (var e = exception; e is not null; e = e.InnerException)
        {
            names.Add(e.GetType().FullName ?? e.GetType().Name);
        }

        return string.Join(" <- ", names);
    }

    private static IEnumerable<string> Secrets(SmtpOptions smtp)
    {
        var password = smtp.Password ?? string.Empty;
        var user = smtp.User ?? string.Empty;
        if (password.Length > 0)
        {
            yield return password;
            yield return Base64(password);
            yield return Base64($"\0{user}\0{password}");
            yield return Base64($"{user}\0{user}\0{password}");
        }

        if (user.Length > 0)
        {
            yield return user;
            yield return Base64(user);
        }
    }

    private static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
}
