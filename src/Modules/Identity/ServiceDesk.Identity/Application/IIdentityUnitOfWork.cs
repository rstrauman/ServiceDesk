namespace ServiceDesk.Identity.Application;

/// <summary>Saves the Identity module's pending changes (audit entries included) in one transaction.</summary>
internal interface IIdentityUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves, or returns <see langword="false"/> when another request changed a row being updated first (its
    /// concurrency stamp no longer matches). Nothing is saved then: the unsaved inserts are dropped and the changed
    /// rows are read again, so the caller can apply its change once more on fresh values.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}
