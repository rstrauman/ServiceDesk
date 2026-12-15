using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceDesk.SharedKernel.Outbox;

/// <summary>Wakes the outbox dispatcher (D-040). Implemented by the Host.</summary>
public interface IOutboxSignal
{
    void Raise();
}

/// <summary>
/// Raises <see cref="IOutboxSignal"/> only after outbox rows are durably committed: straight after
/// <c>SaveChanges</c> when it ran in its own (implicit) transaction, or after the explicit transaction
/// commits. A failed save or a rolled-back transaction raises nothing.
/// </summary>
internal sealed class OutboxCommitInterceptor(IOutboxSignal signal) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, State> _states = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        OnSaving(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        OnSaving(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        OnSaved(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        OnSaved(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Reset(eventData.Context, saving: true);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Reset(eventData.Context, saving: true);
        return Task.CompletedTask;
    }

    public DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        Reset(eventData.Context, saving: false);
        return result;
    }

    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        Reset(eventData.Context, saving: false);
        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => OnCommitted(eventData.Context);

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        OnCommitted(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Reset(eventData.Context, saving: false);

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Reset(eventData.Context, saving: false);
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) => Reset(eventData.Context, saving: false);

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Reset(eventData.Context, saving: false);
        return Task.CompletedTask;
    }

    private void OnSaving(DbContext? context)
    {
        if (context is not null)
        {
            _states.GetOrCreateValue(context).Saving =
                context.ChangeTracker.Entries<OutboxMessage>().Any(e => e.State == EntityState.Added);
        }
    }

    private void OnSaved(DbContext? context)
    {
        if (context is null || !_states.TryGetValue(context, out var state) || !state.Saving)
        {
            return;
        }

        state.Saving = false;
        if (context.Database.CurrentTransaction is null)
        {
            signal.Raise(); // The implicit transaction has already committed.
        }
        else
        {
            state.PendingCommit = true; // Wait for the explicit transaction to commit.
        }
    }

    private void OnCommitted(DbContext? context)
    {
        if (context is not null && _states.TryGetValue(context, out var state) && state.PendingCommit)
        {
            state.PendingCommit = false;
            signal.Raise();
        }
    }

    private void Reset(DbContext? context, bool saving)
    {
        if (context is not null && _states.TryGetValue(context, out var state))
        {
            if (saving)
            {
                state.Saving = false;
            }
            else
            {
                state.PendingCommit = false;
            }
        }
    }

    private sealed class State
    {
        public bool Saving { get; set; }

        public bool PendingCommit { get; set; }
    }
}

public static class OutboxDbContextOptionsExtensions
{
    /// <summary>Adds the commit-only outbox signal to a module's DbContext options.</summary>
    public static DbContextOptionsBuilder UseOutbox(this DbContextOptionsBuilder options, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.AddInterceptors(new OutboxCommitInterceptor(services.GetRequiredService<IOutboxSignal>()));
    }
}
