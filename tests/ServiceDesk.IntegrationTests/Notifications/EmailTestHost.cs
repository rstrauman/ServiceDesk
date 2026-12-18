using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceDesk.Host;
using ServiceDesk.Host.Outbox;
using ServiceDesk.Host.Persistence;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Outbox;
using ServiceDesk.Notifications;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>
/// A generic host with the modules and persistence plumbing exactly as Program registers them, the email jobs on,
/// a fake clock, SMTP pointed at a <see cref="FakeSmtpServer"/> (or Mailpit), and a counter of the SQL commands
/// the Notifications DbContext sends (D-040: quiet when idle).
/// </summary>
internal sealed class EmailTestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan Sweep = TimeSpan.FromMinutes(5);
    public const string SmtpUser = "mailer@example.test";
    public const string SmtpPassword = "Smtp-Pa55-9c1e";

    private readonly IHost _host;

    private EmailTestHost(IHost host, ManualTimeProvider time, CommandCounter commands, CapturingLoggerProvider logs)
    {
        _host = host;
        Time = time;
        Commands = commands;
        Logs = logs;
    }

    public ManualTimeProvider Time { get; }

    /// <summary>Commands sent by the Notifications DbContext only.</summary>
    public CommandCounter Commands { get; }

    public CapturingLoggerProvider Logs { get; }

    public static async Task<EmailTestHost> StartAsync(string connectionString, string smtpHost, int smtpPort, bool authenticate = false)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(
            new HostApplicationBuilderSettings { DisableDefaults = true, EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ServiceDesk"] = connectionString,
            ["Database:MigrateAtStartup"] = "false", // The fixture has migrated already.
            ["Email:JobsEnabled"] = "true",
            ["Email:Smtp:Host"] = smtpHost,
            ["Email:Smtp:Port"] = smtpPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Email:Smtp:Security"] = "None",
            ["Email:Smtp:From"] = "ServiceDesk <noreply@servicedesk.test>",
            ["Email:Smtp:User"] = authenticate ? SmtpUser : null,
            ["Email:Smtp:Password"] = authenticate ? SmtpPassword : null,
        });
        var logs = new CapturingLoggerProvider();
        builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Information);

        var time = new ManualTimeProvider(Start);
        var commands = new CommandCounter();
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddSingleton<IModuleDatabaseProvider>(new CountingDatabaseProvider(
            new SqlServerModuleDatabaseProvider(builder.Configuration), "notifications", commands));
        builder.Services.AddOutboxDispatcher(builder.Configuration);
        builder.Services.AddServiceDeskDatabase(builder.Configuration);
        builder.Services.AddServiceDeskModules(builder.Configuration);

        var host = builder.Build();
        host.Services.ValidateNotificationsModule(); // As Program does after Build().
        await host.StartAsync(TestContext.Current.CancellationToken);
        return new EmailTestHost(host, time, commands, logs);
    }

    public async Task QueueAsync(AuthEmail email)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuthEmailSender>().QueueAsync(email, TestContext.Current.CancellationToken);
    }

    /// <summary>Bounded poll until the sender waits for <paramref name="sweepAt"/> and retention for its next daily run.</summary>
    public Task WaitUntilIdleAsync(DateTimeOffset sweepAt) =>
        OutboxTestHost.EventuallyAsync(
            () => Task.FromResult(Time.PendingTimers.Contains(sweepAt) && Time.PendingTimers.Contains(Start + TimeSpan.FromDays(1))),
            () => $"sender idle until {sweepAt:O}; pending timers: {string.Join(", ", Time.PendingTimers)}");

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
    }

    /// <summary>The Host's provider, plus a command counter on one module's DbContext.</summary>
    private sealed class CountingDatabaseProvider(IModuleDatabaseProvider inner, string schema, CommandCounter commands) : IModuleDatabaseProvider
    {
        public void Configure(DbContextOptionsBuilder options, string contextSchema)
        {
            inner.Configure(options, contextSchema);
            if (contextSchema == schema)
            {
                options.AddInterceptors(commands);
            }
        }
    }
}
