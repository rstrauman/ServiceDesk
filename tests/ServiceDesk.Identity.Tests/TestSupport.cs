using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using ServiceDesk.Directory.Contracts;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.SharedKernel.Ids;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Identity.Tests;

/// <summary>A clock that moves only when a test sets it.</summary>
internal sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 30, 15, 123, TimeSpan.Zero);

    public FixedTimeProvider()
        : this(Now)
    {
    }

    public override DateTimeOffset GetUtcNow() => now;
}

internal static class TestContexts
{
    /// <summary>A SQL Server context that never connects unless a test intercepts its commands.</summary>
    public static IdentityDbContext Create(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseSqlServer("Server=unused.invalid;Database=unused", sql => sql.UseCompatibilityLevel(170))
            .AddInterceptors(interceptors)
            .Options);
}

/// <summary>
/// Configures the module's context the way the Host does, but on a server that does not exist: enough to build
/// Identity's services and the model. Queries are answered as if the database were empty; nothing connects.
/// </summary>
internal sealed class OfflineDatabaseProvider : IModuleDatabaseProvider
{
    public void Configure(DbContextOptionsBuilder options, string schema) =>
        options.UseSqlServer("Server=unused.invalid;Database=unused", sql => sql.UseCompatibilityLevel(170))
            .AddInterceptors(new CapturingInterceptor(typeof(int)));
}

internal static class IdentityServices
{
    /// <summary>The Identity module as the Host registers it, without a database.</summary>
    public static ServiceProvider Build(IConfiguration? configuration = null, string environment = "Development")
    {
        configuration ??= new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(configuration); // Every host registers its configuration; the first-admin seeder reads it.
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = environment });
        services.AddSingleton<IModuleDatabaseProvider, OfflineDatabaseProvider>();
        services.AddScoped<IDirectoryQueries, NoDirectory>(); // The Directory module's contract, as the Host registers it.
        services.AddScoped<IAuthEmailSender, CapturingAuthEmailSender>(); // Notifications' contract.
        services.AddIdentityModule(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public static async Task<IdentityResult> ValidatePasswordAsync(this UserManager<User> users, string password)
    {
        var user = User.CreateStaff("someone@example.test", "Someone", new FixedTimeProvider());
        var errors = new List<IdentityError>();
        foreach (var validator in users.PasswordValidators)
        {
            errors.AddRange((await validator.ValidateAsync(users, user, password)).Errors);
        }

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]);
    }
}

/// <summary>Notifications' auth-email contract, keeping what was queued.</summary>
internal sealed class CapturingAuthEmailSender : IAuthEmailSender
{
    public List<AuthEmail> Queued { get; } = [];

    public Task QueueAsync(AuthEmail email, CancellationToken cancellationToken)
    {
        Queued.Add(email);
        return Task.CompletedTask;
    }
}

/// <summary>A Directory with no teams or organizations.</summary>
internal sealed class NoDirectory : IDirectoryQueries
{
    public Task<IReadOnlyDictionary<UserId, UserTeams>> GetTeamsOfUsersAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<UserId, UserTeams>>(userIds.Distinct().ToDictionary(id => id, _ => UserTeams.None));

    public Task<IReadOnlyDictionary<TeamId, TeamSummary>> GetTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<TeamId, TeamSummary>>(new Dictionary<TeamId, TeamSummary>());

    public Task<IReadOnlyDictionary<OrganizationId, OrganizationSummary>> GetOrganizationsAsync(IReadOnlyCollection<OrganizationId> organizationIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<OrganizationId, OrganizationSummary>>(new Dictionary<OrganizationId, OrganizationSummary>());
}

/// <summary>
/// Records every command EF Core sends to SQL Server, with its parameter values, and answers it without a server:
/// the connection is never opened; an INSERT gets a one-row result holding the generated key, and a query gets no
/// rows. What it records is exactly what would reach the database.
/// </summary>
internal sealed class CapturingInterceptor(Type keyType) : DbCommandInterceptor, IDbConnectionInterceptor
{
    private long _nextKey = 1;

    public List<CapturedCommand> Commands { get; } = [];

    public InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
        InterceptionResult.Suppress();

    public ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(InterceptionResult.Suppress());

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
        InterceptionResult<DbDataReader>.SuppressWithResult(Capture(command));

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(InterceptionResult<DbDataReader>.SuppressWithResult(Capture(command)));

    private DataTableReader Capture(DbCommand command)
    {
        Commands.Add(new CapturedCommand(command.CommandText, [.. command.Parameters.Cast<DbParameter>().Select(p => p.Value)]));

        using var table = new DataTable();
        table.Columns.Add("Id", keyType);
        if (command.CommandText.Contains("INSERT", StringComparison.Ordinal))
        {
            table.Rows.Add(Convert.ChangeType(_nextKey++, keyType, System.Globalization.CultureInfo.InvariantCulture));
        }
        return table.CreateDataReader();
    }
}

internal sealed record CapturedCommand(string Sql, IReadOnlyList<object?> Values);
