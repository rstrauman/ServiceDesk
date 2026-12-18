using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>
/// A minimal in-process SMTP server on loopback, without TLS (TESTING §6: no real mail in tests; Mailpit is not in
/// CI). It speaks just enough ESMTP for MailKit: EHLO, AUTH PLAIN, MAIL, RCPT, DATA, RSET, NOOP, QUIT. With
/// <see cref="RejectAuthentication"/> it answers AUTH with a 535 that echoes the decoded credentials, as a badly
/// behaved server might, so tests can prove they never reach <c>LastError</c>.
/// </summary>
internal sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;

    public FakeSmtpServer()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public bool RejectAuthentication { get; set; }

    /// <summary>Rejects every message after DATA with a 554 that quotes the body's token line, as some filters do (N-2).</summary>
    public bool RejectDataQuotingBody { get; set; }

    public ConcurrentQueue<MimeMessage> Messages { get; } = new();

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => ServeAsync(client));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        try
        {
            await writer.WriteLineAsync("220 fake.smtp.test ESMTP");
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                var verb = line.Split(' ', 2)[0].ToUpperInvariant();
                switch (verb)
                {
                    case "EHLO":
                        await writer.WriteAsync("250-fake.smtp.test\r\n250-AUTH PLAIN\r\n250 8BITMIME\r\n");
                        break;
                    case "AUTH":
                        var parts = line.Split(' ');
                        var initial = parts.Length > 2 ? parts[2] : null;
                        if (initial is null)
                        {
                            await writer.WriteLineAsync("334 ");
                            initial = await reader.ReadLineAsync(_stop.Token) ?? string.Empty;
                        }

                        if (RejectAuthentication)
                        {
                            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(initial)).Replace('\0', ' ');
                            await writer.WriteLineAsync($"535 5.7.8 Authentication failed for{decoded} ({initial})");
                        }
                        else
                        {
                            await writer.WriteLineAsync("235 2.7.0 Authentication successful");
                        }

                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(_stop.Token) is { } dataLine && dataLine != ".")
                        {
                            data.Append(dataLine.StartsWith("..", StringComparison.Ordinal) ? dataLine[1..] : dataLine).Append("\r\n");
                        }

                        using (var mime = new MemoryStream(Encoding.UTF8.GetBytes(data.ToString())))
                        {
                            var message = await MimeMessage.LoadAsync(mime, _stop.Token);
                            if (RejectDataQuotingBody)
                            {
                                var quoted = (message.TextBody ?? string.Empty).ReplaceLineEndings(" ");
                                await writer.WriteLineAsync($"554 5.7.1 Message rejected as spam: {quoted}");
                                break;
                            }

                            Messages.Enqueue(message);
                        }

                        await writer.WriteLineAsync("250 2.0.0 Ok: queued");
                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 2.0.0 Bye");
                        return;
                    default: // HELO, MAIL, RCPT, RSET, NOOP
                        await writer.WriteLineAsync("250 2.0.0 Ok");
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // The client went away or the server is stopping.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stop.Dispose();
    }
}
