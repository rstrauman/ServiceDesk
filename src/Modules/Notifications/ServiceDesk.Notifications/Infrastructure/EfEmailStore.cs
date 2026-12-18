using Microsoft.EntityFrameworkCore;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Infrastructure;

internal sealed class EfEmailStore(NotificationsDbContext db) : IEmailStore
{
    public async Task AddAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        db.EmailMessages.AddRange(messages);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> AddForEventAsync(Guid sourceEventId, IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Any(m => m.SourceEventId != sourceEventId))
        {
            throw new ArgumentException("Every message must come from the given source event.", nameof(messages));
        }

        // The unique index (EmailMessage.SourceEventDedupeIndex) is the backstop; this check keeps a redelivery quiet.
        var existing = await db.EmailMessages.AsNoTracking()
            .Where(m => m.SourceEventId == sourceEventId)
            .Select(m => new { m.Template, m.ToAddress })
            .ToListAsync(cancellationToken);
        var seen = existing.Select(e => Key(e.Template, e.ToAddress)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = messages.Where(m => seen.Add(Key(m.Template, m.ToAddress))).ToList();
        if (added.Count == 0)
        {
            return 0;
        }

        db.EmailMessages.AddRange(added);
        await db.SaveChangesAsync(cancellationToken);
        return added.Count;
    }

    public async Task<IReadOnlyList<EmailMessage>> GetDueAsync(DateTime now, int max, CancellationToken cancellationToken) =>
        await db.EmailMessages
            .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= now)
            .OrderByDescending(m => m.ContainsSecret).ThenBy(m => m.NextAttemptAt).ThenBy(m => m.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public Task<int> ClearOldBodiesAsync(DateTime cutoff, CancellationToken cancellationToken) =>
        db.EmailMessages
            .Where(m => ((m.Status == EmailStatus.Sent && m.SentAt < cutoff) || (m.Status == EmailStatus.Failed && m.CreatedAt < cutoff))
                && (m.TextBody != null || m.HtmlBody != null))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.TextBody, (string?)null).SetProperty(m => m.HtmlBody, (string?)null), cancellationToken);

    // SQL Server compares addresses case-insensitively (default collation), and so does the unique index.
    private static string Key(string template, string toAddress) => $"{template}\n{toAddress}";
}
