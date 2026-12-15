using ServiceDesk.Host.Outbox;
using ServiceDesk.SharedKernel.Outbox;

namespace ServiceDesk.IntegrationTests.Outbox;

/// <summary>Pure rules of the outbox building block (no database).</summary>
public sealed class OutboxRulesTests
{
    [Fact]
    public void EventType_comes_from_the_attribute_not_the_CLR_name() =>
        Assert.Equal("outbox-test.widget-created", IntegrationEventType.Of(typeof(WidgetCreated)));

    [Fact]
    public void EventType_without_attribute_is_rejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => IntegrationEventType.Of(typeof(UnnamedEvent)));
        Assert.Contains("[IntegrationEvent", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddIntegrationEventHandler_without_event_type_name_fails_at_registration() =>
        Assert.Throws<InvalidOperationException>(() =>
            new Microsoft.Extensions.DependencyInjection.ServiceCollection().AddIntegrationEventHandler<UnnamedEvent, UnnamedHandler>());

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(3, 40)]
    [InlineData(9, 2560)]
    [InlineData(10, 3600)] // Capped at one hour.
    [InlineData(40, 3600)]
    public void Backoff_doubles_per_attempt_and_is_capped(int attempts, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OutboxDispatcher.Backoff(TimeSpan.FromSeconds(10), attempts));

    [Fact]
    public void DescribeFailure_keeps_type_names_only_and_fits_the_column()
    {
        var ex = new InvalidOperationException("bob@example.com", new TimeoutException("secret"));

        Assert.Equal("System.InvalidOperationException <- System.TimeoutException", OutboxDispatcher.DescribeFailure(ex));

        Exception deep = new TimeoutException();
        for (var i = 0; i < 50; i++)
        {
            deep = new InvalidOperationException(null, deep);
        }

        Assert.Equal(OutboxEfExtensions.LastErrorMaxLength, OutboxDispatcher.DescribeFailure(deep).Length);
    }

    internal sealed record UnnamedEvent : IIntegrationEvent;

    internal sealed class UnnamedHandler : IIntegrationEventHandler<UnnamedEvent>
    {
        public Task HandleAsync(Guid eventId, UnnamedEvent integrationEvent, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
