using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// Records every command, and every transaction, that Identity's DbContext sends to SQL Server: one entry per round
/// trip. A command entry is its statements' first keywords (e.g. <c>SELECT</c>, or <c>INSERT+UPDATE</c> for a batch).
/// </summary>
internal sealed class DbCommandLog
{
    private readonly ConcurrentQueue<string> _entries = new();
    private Func<Task>? _beforeEachUpdate;
    private Func<string, Task>? _beforeEachCommand;

    public IReadOnlyList<string> Entries => [.. _entries];

    /// <summary>Runs just before every command that contains an UPDATE: e.g. another request saving first, every time.</summary>
    public void BeforeEachUpdate(Func<Task> action) => _beforeEachUpdate = action;

    /// <summary>
    /// Runs just before every command, with its description (e.g. <c>SELECT</c>, <c>INSERT</c>): e.g. a concurrent
    /// request committing at exactly that point.
    /// </summary>
    public void BeforeEachCommand(Func<string, Task> action) => _beforeEachCommand = action;

    public void Clear() => _entries.Clear();

    private async Task RecordAsync(DbCommand command)
    {
        var description = Describe(command);
        _entries.Enqueue(description);
        if (_beforeEachCommand is { } before)
        {
            await before(description);
        }

        if (command.CommandText.Contains("UPDATE", StringComparison.Ordinal) && _beforeEachUpdate is { } action)
        {
            await action();
        }
    }

    /// <summary>Adds the interceptors to the <c>identity</c> schema's DbContext, through the Host's provider setup.</summary>
    public void AddTo(IServiceCollection services)
    {
        var existing = services.Single(d => d.ServiceType == typeof(IModuleDatabaseProvider));
        services.Remove(existing);
        services.AddSingleton<IModuleDatabaseProvider>(sp => new Logging(
            (IModuleDatabaseProvider)ActivatorUtilities.CreateInstance(sp, existing.ImplementationType!), this));
    }

    private static string Describe(DbCommand command) =>
        string.Join('+', command.CommandText
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.Split((char[])[' ', '\r', '\n', '\t'], 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty)
            .Where(k => k is "SELECT" or "INSERT" or "UPDATE" or "DELETE" or "MERGE"));

    private sealed class Logging(IModuleDatabaseProvider inner, DbCommandLog log) : IModuleDatabaseProvider
    {
        public void Configure(DbContextOptionsBuilder options, string schema)
        {
            inner.Configure(options, schema);
            if (schema == "identity")
            {
                options.AddInterceptors(new Commands(log), new Transactions(log));
            }
        }
    }

    private sealed class Commands(DbCommandLog log) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await log.RecordAsync(command);
            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await log.RecordAsync(command);
            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            await log.RecordAsync(command);
            return await base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class Transactions(DbCommandLog log) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            log._entries.Enqueue("BEGIN TRANSACTION");
            return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            log._entries.Enqueue("COMMIT");
            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }
}
