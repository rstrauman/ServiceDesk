using System.Collections.Concurrent;
using ServiceDesk.Notifications.Application;

namespace ServiceDesk.Notifications.Tests.Fakes;

/// <summary>The fake SMTP transport (TESTING §3, §6): records what it sends, or throws <see cref="Failure"/>.</summary>
internal sealed class FakeEmailTransport : IEmailTransport
{
    public ConcurrentQueue<OutgoingEmail> Sent { get; } = new();

    public int Attempts => Volatile.Read(ref _attempts);

    /// <summary>Thrown by every send while set.</summary>
    public Func<Exception>? Failure { get; set; }

    private int _attempts;

    public Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _attempts);
        if (Failure is { } failure)
        {
            throw failure();
        }

        Sent.Enqueue(email);
        return Task.CompletedTask;
    }
}
