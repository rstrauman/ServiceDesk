using ServiceDesk.Host.Seeding;

namespace ServiceDesk.Host.Persistence;

/// <summary>
/// The one place that orders startup database work: <b>migrations first, then reference seeding</b> (B-017, B-010).
/// The two steps run one after the other in a single method, so the order never depends on hosted-service
/// registration order or on <c>HostOptions.ServicesStartConcurrently</c>.
/// <para>
/// It works in <see cref="StartingAsync"/>, which the host completes for every hosted service before it starts any
/// of them, so the web server accepts no request (and no background job runs) until both steps finish. A failure
/// aborts startup.
/// </para>
/// </summary>
internal sealed class DatabaseStartupRunner(ModuleMigrator migrator, ReferenceSeedingRunner seeding) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        await migrator.RunAtStartupAsync(cancellationToken);
        await seeding.RunAsync(cancellationToken);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
