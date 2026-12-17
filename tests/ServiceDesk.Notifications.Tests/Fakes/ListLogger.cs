using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ServiceDesk.Notifications.Tests.Fakes;

internal sealed record LogLine(LogLevel Level, string Message, Exception? Exception);

/// <summary>Captures formatted log lines.</summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    public ConcurrentQueue<LogLine> Lines { get; } = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lines.Enqueue(new LogLine(logLevel, formatter(state, exception), exception));
}
