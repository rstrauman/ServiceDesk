using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServiceDesk.Host.Seeding;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Host.Persistence;

/// <summary>Configuration section <c>Database</c> (DATABASE §1, B-017).</summary>
internal sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>
    /// Apply every module's pending migrations at startup. Unset means <c>true</c> in Development and <c>false</c>
    /// elsewhere: deployments apply an idempotent script or migration bundle instead (DATABASE §1).
    /// </summary>
    public bool? MigrateAtStartup { get; set; }
}

/// <summary>
/// Applies the migrations of every module DbContext registered with <c>AddModuleDbContext</c>, one context at a
/// time in registration order, each in its own scope. EF Core takes a database lock while migrating, so two
/// instances starting together don't race. Called by <see cref="DatabaseStartupRunner"/> before reference seeding.
/// </summary>
internal sealed partial class ModuleMigrator
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IOptions<DatabaseOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ModuleMigrator> _logger;
    private readonly ModuleDbContextRegistration[] _registrations;

    public ModuleMigrator(
        IServiceScopeFactory scopes,
        IOptions<DatabaseOptions> options,
        TimeProvider time,
        ILogger<ModuleMigrator> logger,
        IEnumerable<ModuleDbContextRegistration> registrations)
    {
        (_scopes, _options, _time, _logger) = (scopes, options, time, logger);
        _registrations = [.. registrations];
    }

    public IReadOnlyList<ModuleDbContextRegistration> Registrations => _registrations;

    /// <summary>Migrates unless there is nothing registered, this is the OpenAPI export, or <c>Database:MigrateAtStartup</c> is off.</summary>
    public Task RunAtStartupAsync(CancellationToken cancellationToken)
    {
        if (_registrations.Length == 0)
        {
            LogNoContexts();
            return Task.CompletedTask;
        }

        if (ReferenceSeedingRunner.IsDocumentGenerator(Assembly.GetEntryAssembly()?.GetName().Name))
        {
            LogSkippedForDocumentGeneration();
            return Task.CompletedTask;
        }

        if (_options.Value.MigrateAtStartup != true)
        {
            LogDisabled(_registrations.Length);
            return Task.CompletedTask;
        }

        return MigrateAllAsync(cancellationToken);
    }

    /// <summary>Applies every pending migration of every registered context. Also used by the integration-test databases.</summary>
    public async Task MigrateAllAsync(CancellationToken cancellationToken)
    {
        foreach (var registration in _registrations)
        {
            var name = registration.DbContextType.Name;
            var started = _time.GetTimestamp();
            int applied;
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var db = (DbContext)scope.ServiceProvider.GetRequiredService(registration.DbContextType);
                applied = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
                await db.Database.MigrateAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var error = ReferenceSeedingRunner.DescribeFailure(ex);
                LogFailed(name, error, ex.StackTrace ?? string.Empty);

                // No inner exception: the host logs what startup throws, and a message may hold the connection string.
                throw new InvalidOperationException($"Migrating {name} failed ({error}). Startup is aborted.");
            }

            LogMigrated(name, applied, (long)_time.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    [LoggerMessage(1, LogLevel.Debug, "No module DbContexts are registered; nothing to migrate.")]
    private partial void LogNoContexts();

    [LoggerMessage(2, LogLevel.Information, "Startup migrations are off (Database:MigrateAtStartup=false); skipped {Count} module DbContext(s).")]
    private partial void LogDisabled(int count);

    [LoggerMessage(3, LogLevel.Debug, "Startup migrations skipped: running under the build-time OpenAPI export.")]
    private partial void LogSkippedForDocumentGeneration();

    [LoggerMessage(4, LogLevel.Information, "Migrated {DbContext}: applied {Applied} migration(s) in {ElapsedMs} ms.")]
    private partial void LogMigrated(string dbContext, int applied, long elapsedMs);

    // Type names and the stack trace only, never the exception message (it may hold a secret).
    [LoggerMessage(5, LogLevel.Critical, "Migrating {DbContext} failed with {ErrorType}. Startup is aborted.\n{StackTrace}")]
    private partial void LogFailed(string dbContext, string errorType, string stackTrace);
}
