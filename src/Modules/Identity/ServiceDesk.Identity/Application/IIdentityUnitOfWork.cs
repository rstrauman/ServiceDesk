using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Application;

/// <summary>Saves the Identity module's pending changes (audit entries included) in one transaction.</summary>
internal interface IIdentityUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Drops unsaved changes to <paramref name="user"/> and reads it again, e.g. after a concurrency failure.</summary>
    Task ReloadAsync(User user, CancellationToken cancellationToken);
}
