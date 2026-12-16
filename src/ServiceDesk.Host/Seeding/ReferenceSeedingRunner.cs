using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.Host.Seeding;

/// <summary>
/// Runs every registered <see cref="IReferenceSeeder"/> at startup (DATABASE §10, B-010).
/// <para>
/// It works in <see cref="IHostedLifecycleService.StartingAsync"/>, which the host completes for all services
/// before it starts any of them: the web server (so no request is served before seeding finishes) and the
/// background jobs. A failure there aborts startup. Startup migrations, if ever added, must run before this.
/// </para>
/// </summary>
internal sealed partial class ReferenceSeedingRunner : IHostedLifecycleService
{
    public const string LockResource = "ServiceDesk.ReferenceSeeding";

    /// <summary>The build-time OpenAPI export runs Program with no configuration (API_CONTRACTS §1.7).</summary>
    internal const string DocumentGeneratorAssembly = "GetDocument.Insider";

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _configuration;
    private readonly ReferenceSeedingOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ReferenceSeedingRunner> _logger;
    private readonly Type[] _seederTypes;

    public ReferenceSeedingRunner(
        IServiceScopeFactory scopes,
        IConfiguration configuration,
        IOptions<ReferenceSeedingOptions> options,
        TimeProvider time,
        ILogger<ReferenceSeedingRunner> logger,
        IEnumerable<ReferenceSeederRegistration> registrations)
    {
        (_scopes, _configuration, _options, _time, _logger) = (scopes, configuration, options.Value, time, logger);
        _seederTypes = [.. registrations.Select(r => r.SeederType).Distinct()];
    }

    internal static bool IsDocumentGenerator(string? entryAssemblyName) =>
        string.Equals(entryAssemblyName, DocumentGeneratorAssembly, StringComparison.Ordinal);

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        if (_seederTypes.Length == 0)
        {
            LogNoSeeders(); // Never touches the database.
            return Task.CompletedTask;
        }

        if (IsDocumentGenerator(Assembly.GetEntryAssembly()?.GetName().Name))
        {
            LogSkippedForDocumentGeneration();
            return Task.CompletedTask;
        }

        if (!_options.Enabled)
        {
            LogDisabled(_seederTypes.Length);
            return Task.CompletedTask;
        }

        return SeedAsync(cancellationToken);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Exception type names (and SQL error numbers) only: a message could hold a secret or personal data.</summary>
    internal static string DescribeFailure(Exception ex)
    {
        var names = new List<string>();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            var name = e.GetType().FullName ?? e.GetType().Name;
            names.Add(e is SqlException sql ? $"{name} ({string.Join(", ", sql.Errors.Cast<SqlError>().Select(x => x.Number))})" : name);
        }

        return string.Join(" <- ", names);
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
    {
        var seeders = Discover();
        var connectionString = _configuration.GetConnectionString("ServiceDesk");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Reference seeding needs ConnectionStrings:ServiceDesk ({seeders.Count} seeder(s) registered). Set it, or set Seeding:Enabled=false.");
        }

        var waitStarted = _time.GetTimestamp();
        SqlApplicationLock appLock;
        try
        {
            appLock = await SqlApplicationLock.AcquireAsync(connectionString, LockResource, _options.LockTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var error = DescribeFailure(ex);
            LogLockFailed(LockResource, _options.LockTimeout, error);
            throw new InvalidOperationException($"Reference seeding could not take the application lock '{LockResource}' ({error}). Startup is aborted.");
        }

        await using (appLock)
        {
            LogLockAcquired(LockResource, (long)_time.GetElapsedTime(waitStarted).TotalMilliseconds);
            foreach (var (type, name) in seeders)
            {
                await RunOneAsync(type, name, cancellationToken);
            }
        }
    }

    /// <summary>Reads each seeder's name and order (in a throwaway scope), sorted by order, then name.</summary>
    private List<(Type Type, string Name)> Discover()
    {
        using var scope = _scopes.CreateScope();
        var found = _seederTypes
            .Select(t => (Type: t, Seeder: (IReferenceSeeder)scope.ServiceProvider.GetRequiredService(t)))
            .Select(x => (x.Type, x.Seeder.Name, x.Seeder.Order))
            .ToList();

        if (found.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.Name)) is { Type: not null } unnamed)
        {
            throw new InvalidOperationException($"Reference seeder {unnamed.Type.FullName} has no name.");
        }

        if (found.GroupBy(x => x.Name, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } clash)
        {
            throw new InvalidOperationException($"More than one reference seeder is named '{clash.Key}'.");
        }

        return [.. found.OrderBy(x => x.Order).ThenBy(x => x.Name, StringComparer.Ordinal).Select(x => (x.Type, x.Name))];
    }

    private async Task RunOneAsync(Type type, string name, CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var seeder = (IReferenceSeeder)scope.ServiceProvider.GetRequiredService(type);
            await seeder.SeedAsync(scope.ServiceProvider, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var error = DescribeFailure(ex);
            LogSeederFailed(name, ElapsedMs(started), error, ex.StackTrace ?? string.Empty);

            // No inner exception: the host logs what startup throws, and the original message may hold a secret.
            throw new InvalidOperationException($"Reference seeder '{name}' failed ({error}). Startup is aborted.");
        }

        LogSeederCompleted(name, ElapsedMs(started));
    }

    private long ElapsedMs(long started) => (long)_time.GetElapsedTime(started).TotalMilliseconds;

    [LoggerMessage(1, LogLevel.Debug, "No reference seeders are registered; nothing to seed.")]
    private partial void LogNoSeeders();

    [LoggerMessage(2, LogLevel.Information, "Reference seeding is disabled (Seeding:Enabled=false); skipped {Count} seeder(s).")]
    private partial void LogDisabled(int count);

    [LoggerMessage(3, LogLevel.Debug, "Reference seeding skipped: running under the build-time OpenAPI export.")]
    private partial void LogSkippedForDocumentGeneration();

    [LoggerMessage(4, LogLevel.Debug, "Acquired application lock {LockResource} after {WaitMs} ms.")]
    private partial void LogLockAcquired(string lockResource, long waitMs);

    [LoggerMessage(5, LogLevel.Critical, "Reference seeding could not take application lock {LockResource} within {LockTimeout}: {ErrorType}. Startup is aborted.")]
    private partial void LogLockFailed(string lockResource, TimeSpan lockTimeout, string errorType);

    [LoggerMessage(6, LogLevel.Information, "Reference seeder {Seeder} completed in {ElapsedMs} ms.")]
    private partial void LogSeederCompleted(string seeder, long elapsedMs);

    // Type names and the stack trace only, never the exception message (it may hold a secret or personal data).
    [LoggerMessage(7, LogLevel.Critical, "Reference seeder {Seeder} failed after {ElapsedMs} ms with {ErrorType}. Startup is aborted.\n{StackTrace}")]
    private partial void LogSeederFailed(string seeder, long elapsedMs, string errorType, string stackTrace);
}
