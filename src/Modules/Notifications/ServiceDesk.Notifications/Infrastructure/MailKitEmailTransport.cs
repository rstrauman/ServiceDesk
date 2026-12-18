using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using ServiceDesk.Notifications.Application;

namespace ServiceDesk.Notifications.Infrastructure;

/// <summary>
/// Sends through SMTP with MailKit (D-039), one connection per message, with the TLS mode from
/// <c>Email:Smtp:Security</c> (outside Development only <c>StartTls</c> or <c>SslOnConnect</c> pass startup, D-047) and
/// <c>Email:Smtp:Timeout</c> on every operation (S-2). Every failure is wrapped in an <see cref="EmailDeliveryException"/>
/// that says whether the connection (or configuration) failed, so the sender can stop the cycle without knowing MailKit.
/// No protocol logger is attached, so credentials and bodies are never written anywhere.
/// </summary>
internal sealed class MailKitEmailTransport(IOptions<EmailOptions> options) : IEmailTransport
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        var smtp = options.Value.Smtp;
        if (string.IsNullOrWhiteSpace(smtp.Host))
        {
            throw Unavailable(new InvalidOperationException("Email:Smtp:Host is not set."));
        }

        if (string.IsNullOrWhiteSpace(smtp.From) || !MailboxAddress.TryParse(smtp.From, out var from))
        {
            throw Unavailable(new InvalidOperationException("Email:Smtp:From is not set to a valid mailbox."));
        }

        using var message = new MimeMessage();
        message.From.Add(from);
        message.To.Add(MailboxAddress.Parse(email.ToAddress));
        message.Subject = email.Subject;
        message.Body = new BodyBuilder { TextBody = email.TextBody, HtmlBody = email.HtmlBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = (int)smtp.Timeout.TotalMilliseconds };
        var connected = false;
        try
        {
            await client.ConnectAsync(smtp.Host, smtp.Port, Map(smtp.Security), cancellationToken);
            if (!string.IsNullOrEmpty(smtp.User))
            {
                await client.AuthenticateAsync(smtp.User, smtp.Password ?? string.Empty, cancellationToken);
            }

            connected = true;
            await client.SendAsync(new SendRequest(message), cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EmailDeliveryException("SMTP delivery failed.", ex)
            {
                // Anything before the server accepted us is the connection; afterwards only transport-level errors are.
                ConnectionFailed = !connected || IsConnectionLevel(ex),
                SmtpStatusCode = StatusCode(ex),
            };
        }
    }

    internal static SecureSocketOptions Map(SmtpSecurity security) => security switch
    {
        SmtpSecurity.None => SecureSocketOptions.None,
        SmtpSecurity.StartTls => SecureSocketOptions.StartTls,
        SmtpSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        _ => throw new ArgumentOutOfRangeException(nameof(security)),
    };

    /// <summary>
    /// Socket, TLS, authentication, not-connected, timeout (MailKit reports its own timeout as a cancellation or a
    /// <see cref="TimeoutException"/>), protocol and I/O failures. A command rejected by the server (e.g. 550 for one
    /// recipient) is about the message, not the connection.
    /// </summary>
    internal static bool IsConnectionLevel(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is SocketException or SslHandshakeException or AuthenticationException or ServiceNotConnectedException
                or TimeoutException or OperationCanceledException or SmtpProtocolException or IOException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The SMTP reply code of a rejected command anywhere in the chain (e.g. 535 inside an authentication failure).</summary>
    internal static int? StatusCode(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is SmtpCommandException command)
            {
                return (int)command.StatusCode;
            }
        }

        return null;
    }

    private static EmailDeliveryException Unavailable(Exception configuration) =>
        new("SMTP is not configured.", configuration) { ConnectionFailed = true };
}
