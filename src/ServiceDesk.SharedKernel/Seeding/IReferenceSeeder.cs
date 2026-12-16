namespace ServiceDesk.SharedKernel.Seeding;

/// <summary>
/// Writes one module's reference data (roles, default priorities, the provider settings row, ...) at startup
/// (DATABASE §10). The Host runs every registered seeder before the app accepts requests, in ascending
/// <see cref="Order"/> (then <see cref="Name"/>), each in its own DI scope, while holding a SQL Server
/// application lock, so concurrent instances never seed at the same time.
/// <para>
/// A seeder must be <b>idempotent</b>: check, then insert only what is missing. It runs on every startup.
/// Never use EF Core <c>HasData</c>: environment-specific values must stay out of migrations.
/// </para>
/// </summary>
public interface IReferenceSeeder
{
    /// <summary>A stable, unique name used in logs, e.g. <c>Identity.Roles</c>. Must not contain secrets.</summary>
    string Name { get; }

    /// <summary>Seeders run in ascending order. Use it when one seeder depends on another's rows.</summary>
    int Order { get; }

    /// <summary>
    /// Seeds missing reference rows. <paramref name="services"/> is the seeder's own scope, for resolving the
    /// module's DbContext and other scoped services. Throwing aborts startup.
    /// </summary>
    Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken);
}
