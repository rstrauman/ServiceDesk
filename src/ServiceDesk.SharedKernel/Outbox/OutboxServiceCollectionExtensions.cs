using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.SharedKernel.Outbox;

/// <summary>A DbContext whose outbox the Host's dispatcher drains.</summary>
public sealed record OutboxRegistration(Type DbContextType);

/// <summary>One handler for one event type. <see cref="InvokeAsync"/> deserializes and calls the handler.</summary>
public sealed record IntegrationEventHandlerRegistration(
    string EventType,
    Type EventClrType,
    Type HandlerType,
    Func<IServiceProvider, Guid, string, CancellationToken, Task> InvokeAsync);

public static class OutboxServiceCollectionExtensions
{
    /// <summary>Registers a module DbContext (mapped with <c>AddOutbox</c>) for dispatch. Call from <c>Add&lt;Name&gt;Module</c>.</summary>
    public static IServiceCollection AddOutbox<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext =>
        services.AddSingleton(new OutboxRegistration(typeof(TDbContext)));

    /// <summary>Subscribes <typeparamref name="THandler"/> (resolved per delivery, in its own scope) to <typeparamref name="TEvent"/>.</summary>
    public static IServiceCollection AddIntegrationEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        services.AddScoped<THandler>();
        return services.AddSingleton(new IntegrationEventHandlerRegistration(
            IntegrationEventType.Of(typeof(TEvent)),
            typeof(TEvent),
            typeof(THandler),
            (provider, eventId, payload, ct) =>
            {
                var integrationEvent = JsonSerializer.Deserialize<TEvent>(payload, JsonSerializerOptions.Web)
                    ?? throw new JsonException("The payload is null.");
                return provider.GetRequiredService<THandler>().HandleAsync(eventId, integrationEvent, ct);
            }));
    }
}
