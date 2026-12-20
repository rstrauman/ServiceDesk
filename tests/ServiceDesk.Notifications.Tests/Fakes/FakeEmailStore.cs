using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Tests.Fakes;

/// <summary>
/// An in-memory <see cref="IEmailStore"/> with the EF store's semantics, counting every call that would reach the
/// database (to prove the sender is quiet when idle). Messages are the same instances the sender changes, like
/// tracked entities. Thread-safe enough for one sender plus the test thread.
/// </summary>
internal sealed class FakeEmailStore : IEmailStore
{
    private readonly Lock _lock = new();
    private readonly List<EmailMessage> _messages = [];
    private int _calls;

    /// <summary>Thrown by every call while set (e.g. the database is down).</summary>
    public Exception? Failure { get; set; }

    public int Calls => Volatile.Read(ref _calls);

    public int Saves { get; private set; }

    public DateTime? LastCutoff { get; private set; }

    public IReadOnlyList<EmailMessage> Messages
    {
        get
        {
            lock (_lock)
            {
                return [.. _messages];
            }
        }
    }

    public Task AddAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        Call();
        lock (_lock)
        {
            _messages.AddRange(messages);
        }

        return Task.CompletedTask;
    }

    public Task<bool> AddWithinLimitAsync(
        EmailMessage message, IReadOnlyCollection<string> cappedTemplates, int limit, DateTime since, CancellationToken cancellationToken)
    {
        Call();
        lock (_lock)
        {
            var recent = _messages.Count(m => cappedTemplates.Contains(m.Template)
                && string.Equals(m.ToAddress, message.ToAddress, StringComparison.OrdinalIgnoreCase)
                && m.CreatedAt >= since);
            if (recent >= limit)
            {
                return Task.FromResult(false);
            }

            _messages.Add(message);
            return Task.FromResult(true);
        }
    }

    public Task<int> AddForEventAsync(Guid sourceEventId, IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        Call();
        lock (_lock)
        {
            var added = 0;
            foreach (var message in messages)
            {
                if (!_messages.Any(m => m.SourceEventId == sourceEventId
                    && m.Template == message.Template
                    && string.Equals(m.ToAddress, message.ToAddress, StringComparison.OrdinalIgnoreCase)))
                {
                    _messages.Add(message);
                    added++;
                }
            }

            return Task.FromResult(added);
        }
    }

    public Task<IReadOnlyList<EmailMessage>> GetDueAsync(DateTime now, int max, CancellationToken cancellationToken)
    {
        Call();
        lock (_lock)
        {
            IReadOnlyList<EmailMessage> due = [.. _messages
                .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= now)
                .OrderByDescending(m => m.ContainsSecret)
                .ThenBy(m => m.NextAttemptAt)
                .Take(max)];
            return Task.FromResult(due);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Call();
        Saves++;
        return Task.CompletedTask;
    }

    public Task<int> ClearOldBodiesAsync(DateTime cutoff, CancellationToken cancellationToken)
    {
        Call();
        LastCutoff = cutoff;
        lock (_lock)
        {
            var old = _messages
                .Where(m => ((m.Status == EmailStatus.Sent && m.SentAt < cutoff) || (m.Status == EmailStatus.Failed && m.CreatedAt < cutoff))
                    && m.TextBody is not null)
                .ToList();
            old.ForEach(m => m.ClearBodies());
            return Task.FromResult(old.Count);
        }
    }

    private void Call()
    {
        Interlocked.Increment(ref _calls);
        if (Failure is { } failure)
        {
            throw failure;
        }
    }
}
