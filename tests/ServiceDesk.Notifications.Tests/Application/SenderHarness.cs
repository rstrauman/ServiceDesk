using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Tests.Fakes;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>The email sender on a fake clock, fake store and fake transport. Disposing stops it.</summary>
internal sealed class SenderHarness : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan Sweep = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    private readonly ServiceProvider _services;

    public SenderHarness(EmailOptions? options = null, string environment = "Development")
    {
        Options = options ?? new EmailOptions();
        Options.Smtp.User ??= "mailer@example.test";
        Options.Smtp.Password ??= "Smtp-Pa55-9c1e";
        var services = new ServiceCollection();
        services.AddSingleton(Store);
        services.AddScoped<IEmailStore>(sp => sp.GetRequiredService<FakeEmailStore>());
        _services = services.BuildServiceProvider();
        Queue = new EmailQueue(Store, Signal, Time);
        Sender = new EmailSender(_services.GetRequiredService<IServiceScopeFactory>(), Signal, Transport, Microsoft.Extensions.Options.Options.Create(Options), Time,
            new HostingEnvironment { EnvironmentName = environment }, Logger);
    }

    public EmailOptions Options { get; }

    public ManualTimeProvider Time { get; } = new(Start);

    public FakeEmailStore Store { get; } = new();

    public FakeEmailTransport Transport { get; } = new();

    public EmailSignal Signal { get; } = new();

    public ListLogger<EmailSender> Logger { get; } = new();

    public EmailQueue Queue { get; }

    public EmailSender Sender { get; }

    public async Task StartAsync() => await Sender.StartAsync(TestContext.Current.CancellationToken);

    /// <summary>Queues an auth email: always a secret (S-1).</summary>
    public Task QueueAuthAsync(string to = "ada@example.test") =>
        Queue.QueueAsync(new AuthEmail(to, AuthEmailKind.PasswordReset, "Reset your password", "text token-123", "<p>html token-123</p>"), TestContext.Current.CancellationToken);

    /// <summary>Queues an ordinary (non-secret) ticket email for a new source event.</summary>
    public Task QueueEventAsync(string to = "ada@example.test") =>
        Queue.QueueForEventAsync(
            Guid.CreateVersion7(),
            [new EmailDraft(to, new RenderedEmail("AgentReplied", "Reset your password", "text token-123", "<p>html token-123</p>"))],
            TestContext.Current.CancellationToken);

    /// <summary>Bounded poll until the sender is idle for the <paramref name="waits"/>-th time, until <paramref name="until"/>.</summary>
    public Task WaitUntilIdleAsync(int waits, DateTimeOffset until) =>
        EventuallyAsync(
            () => Sender.Waits == waits && Sender.WaitingUntil == until,
            () => $"idle #{waits} until {until:O}; actual idle #{Sender.Waits} until {Sender.WaitingUntil:O}");

    /// <summary>Bounded poll; never a fixed sleep (TESTING §1.3).</summary>
    public static async Task EventuallyAsync(Func<bool> condition, Func<string> describe)
    {
        var deadline = TimeProvider.System.GetUtcNow() + _timeout;
        while (!condition())
        {
            if (TimeProvider.System.GetUtcNow() > deadline)
            {
                Assert.Fail($"Timed out waiting for: {describe()}");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Sender.StopAsync(CancellationToken.None);
        Sender.Dispose();
        await _services.DisposeAsync();
    }

    public EmailMessage Single() => Assert.Single(Store.Messages);
}
