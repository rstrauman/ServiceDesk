using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host.Outbox;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.IntegrationTests.Outbox;

/// <summary>
/// A generic host wired the way a module wires the outbox (DbContext with <c>UseOutbox</c>,
/// <c>AddOutbox</c>, handler registrations) plus the Host's <c>AddOutboxDispatcher</c>, on a fake clock.
/// </summary>
internal sealed class OutboxTestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    private readonly IHost _host;

    private OutboxTestHost(IHost host, ManualTimeProvider time, CommandCounter commands, CapturingLoggerProvider logs)
    {
        _host = host;
        Time = time;
        Commands = commands;
        Logs = logs;
    }

    public ManualTimeProvider Time { get; }

    public CommandCounter Commands { get; }

    public CapturingLoggerProvider Logs { get; }

    public DeliveryLog Deliveries => _host.Services.GetRequiredService<DeliveryLog>();

    public CountingSignal Signal => _host.Services.GetRequiredService<CountingSignal>();

    public OutboxDispatcher Dispatcher => _host.Services.GetRequiredService<OutboxDispatcher>();

    public static async Task<OutboxTestHost> StartAsync(OutboxDatabase database, Dictionary<string, string?>? settings = null)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings ?? []);
        var logs = new CapturingLoggerProvider();
        builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Information);

        var time = new ManualTimeProvider(Start);
        var commands = new CommandCounter();
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddOutboxDispatcher(builder.Configuration);
        builder.Services.AddSingleton(sp => new CountingSignal(sp.GetRequiredService<OutboxSignal>()));
        builder.Services.AddSingleton<IOutboxSignal>(sp => sp.GetRequiredService<CountingSignal>());

        // What a module does in Add<Name>Module:
        builder.Services.AddDbContext<OutboxTestDbContext>((sp, options) =>
            OutboxTestDbContext.Configure(options, database.ConnectionString).UseOutbox(sp).AddInterceptors(commands));
        builder.Services.AddOutbox<OutboxTestDbContext>();
        builder.Services.AddIntegrationEventHandler<WidgetCreated, WidgetCreatedHandler>();
        builder.Services.AddIntegrationEventHandler<PoisonEvent, PoisonHandler>();
        builder.Services.AddIntegrationEventHandler<ReceiptRequested, ReceiptHandler>();
        builder.Services.AddSingleton<DeliveryLog>();

        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        return new OutboxTestHost(host, time, commands, logs);
    }

    public async Task<T> WithDbAsync<T>(Func<OutboxTestDbContext, Task<T>> action)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<OutboxTestDbContext>());
    }

    public Task WithDbAsync(Func<OutboxTestDbContext, Task> action) =>
        WithDbAsync(async db =>
        {
            await action(db);
            return true;
        });

    public Task<OutboxMessage> RowAsync(Guid id) =>
        WithDbAsync(db => db.Outbox.AsNoTracking().SingleAsync(m => m.Id == id));

    /// <summary>Commits a widget and its event with plain SaveChanges (implicit transaction).</summary>
    public Task<Guid> CommitWidgetAsync(string name) =>
        WithDbAsync(async db =>
        {
            db.Widgets.Add(new Widget { Name = name });
            var id = db.AddIntegrationEvent(new WidgetCreated(0, name), Time);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Bounded poll until the dispatcher is idle for the <paramref name="waits"/>-th time, until <paramref name="until"/>.</summary>
    public Task WaitUntilIdleAsync(int waits, DateTimeOffset until) =>
        EventuallyAsync(
            () => Task.FromResult(Dispatcher.Waits == waits && Dispatcher.WaitingUntil == until),
            () => $"idle #{waits} until {until:O}; actual idle #{Dispatcher.Waits} until {Dispatcher.WaitingUntil:O}");

    /// <summary>
    /// Bounded poll until the dispatcher is idle with nothing due on the fake clock, i.e. it has finished
    /// reacting to the last <see cref="ManualTimeProvider.Advance"/>.
    /// </summary>
    public Task WaitUntilCaughtUpAsync() =>
        EventuallyAsync(
            () => Task.FromResult(Dispatcher.WaitingUntil is { } until && until > Time.GetUtcNow()),
            () => $"dispatcher idle after {Time.GetUtcNow():O}; actual idle until {Dispatcher.WaitingUntil:O}");

    /// <summary>Bounded poll with a timeout; never a fixed sleep (TESTING §1.3).</summary>
    public static async Task EventuallyAsync(Func<Task<bool>> condition, Func<string> describe)
    {
        var deadline = DateTime.UtcNow + _timeout;
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting for: {describe()}");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
    }
}
