using System.Net;
using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Infrastructure;

namespace ServiceDesk.Notifications.Tests.Infrastructure;

/// <summary>S-2: the MailKit transport applies <c>Email:Smtp:Timeout</c> and classifies failures without leaking MailKit types to the sender.</summary>
public sealed class MailKitEmailTransportTests
{
    private static readonly OutgoingEmail _email = new("ada@example.test", "Subject", "text", "<p>html</p>");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task S2_a_server_that_never_answers_times_out_as_a_connection_failure()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start(); // Accepts connections (backlog) but never sends the SMTP greeting.
        var transport = Transport(((IPEndPoint)silent.LocalEndpoint).Port, TimeSpan.FromSeconds(1));
        var started = TimeProvider.System.GetTimestamp();

        var error = await Assert.ThrowsAsync<EmailDeliveryException>(() => transport.SendAsync(_email, Ct));

        Assert.True(error.ConnectionFailed);
        Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(20), "The timeout must bound the hang.");
    }

    [Fact]
    public async Task S2_a_refused_connection_is_a_connection_failure()
    {
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }

        var error = await Assert.ThrowsAsync<EmailDeliveryException>(() => Transport(port, TimeSpan.FromSeconds(5)).SendAsync(_email, Ct));

        Assert.True(error.ConnectionFailed);
        Assert.Null(error.SmtpStatusCode);
    }

    [Fact]
    public async Task Missing_configuration_fails_fast_as_a_connection_failure()
    {
        var transport = new MailKitEmailTransport(Microsoft.Extensions.Options.Options.Create(new EmailOptions()));

        var error = await Assert.ThrowsAsync<EmailDeliveryException>(() => transport.SendAsync(_email, Ct));

        Assert.True(error.ConnectionFailed);
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public void S2_connection_level_exceptions_are_classified_and_command_rejections_are_not()
    {
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new SocketException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new SslHandshakeException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new AuthenticationException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new ServiceNotConnectedException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new TimeoutException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new OperationCanceledException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new IOException()));
        Assert.True(MailKitEmailTransport.IsConnectionLevel(new InvalidOperationException("wrapped", new SocketException())));
        Assert.False(MailKitEmailTransport.IsConnectionLevel(
            new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "550 no such user")));
    }

    private static MailKitEmailTransport Transport(int port, TimeSpan timeout) =>
        new(Microsoft.Extensions.Options.Options.Create(new EmailOptions
        {
            Smtp = new SmtpOptions { Host = "127.0.0.1", Port = port, Security = SmtpSecurity.None, From = "noreply@example.test", Timeout = timeout },
        }));
}
