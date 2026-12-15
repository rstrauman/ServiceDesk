using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.Host.Outbox;

/// <summary>Configuration section <c>Outbox</c> (ARCHITECTURE §3.2).</summary>
internal sealed class OutboxOptions
{
    /// <summary>Fallback sweep (also run at startup). The only DB activity while idle (D-040).</summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>After this many failed attempts an event is no longer retried.</summary>
    public int MaxAttempts { get; set; } = 10;

    public int BatchSize { get; set; } = 50;

    /// <summary>Delay before the first retry; doubles per attempt, capped at one hour.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>In-process wake-up for the dispatcher. Holds at most one pending signal, so none is lost.</summary>
internal sealed class OutboxSignal : IOutboxSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Raise() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(CancellationToken cancellationToken) => await _channel.Reader.ReadAsync(cancellationToken);
}

public static class OutboxDispatcherExtensions
{
    /// <summary>Registers the outbox dispatcher. Modules register their outboxes and handlers themselves.</summary>
    public static IServiceCollection AddOutboxDispatcher(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection("Outbox"))
            .Validate(o => o.SweepInterval > TimeSpan.Zero && o.RetryBaseDelay > TimeSpan.Zero && o.MaxAttempts > 0 && o.BatchSize > 0,
                "Outbox: SweepInterval, RetryBaseDelay, MaxAttempts and BatchSize must be positive.")
            .ValidateOnStart();
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<IOutboxSignal>(sp => sp.GetRequiredService<OutboxSignal>());
        services.AddSingleton<OutboxDispatcher>();
        return services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
    }
}
