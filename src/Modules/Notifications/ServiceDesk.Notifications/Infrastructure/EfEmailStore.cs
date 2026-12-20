using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;

namespace ServiceDesk.Notifications.Infrastructure;

internal sealed class EfEmailStore(NotificationsDbContext db) : IEmailStore
{
    /// <summary>Addresses are counted case-insensitively whatever the database's default collation (D-055).</summary>
    private const string _caseInsensitiveCollation = "Latin1_General_100_CI_AS";

    public async Task AddAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);
        db.EmailMessages.AddRange(messages);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// One transaction: an exclusive application lock on the address (by a hash, so the address never appears in a
    /// lock name or a lock wait), the count, then the INSERT. Concurrent sends to one address queue up on the lock, so
    /// the limit is exact; other addresses don't wait.
    /// </summary>
    public async Task<bool> AddWithinLimitAsync(
        EmailMessage message, IReadOnlyCollection<string> cappedTemplates, int limit, DateTime since, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(cappedTemplates);
        var address = message.ToAddress.ToUpperInvariant();
        var resource = "notifications.auth-email-limit:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)));
        var templates = cappedTemplates.ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await db.Database.SqlQuery<int>(
            $"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            SELECT @result AS [Value];
            """).ToListAsync(cancellationToken);
        if (locked is not [>= 0])
        {
            throw new TimeoutException("The auth-email limit lock was not granted.");
        }

        var recent = await db.EmailMessages
            .Where(m => templates.Contains(m.Template)
                && EF.Functions.Collate(m.ToAddress, _caseInsensitiveCollation) == message.ToAddress
                && m.CreatedAt >= since)
            .CountAsync(cancellationToken);
        if (recent >= limit)
        {
            return false; // Disposing the transaction rolls it back, which releases the lock.
        }

        db.EmailMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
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
