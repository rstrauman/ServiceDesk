using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceDesk.Host.Seeding;

/// <summary>Configuration section <c>Seeding</c> (DATABASE §10, B-010).</summary>
internal sealed class ReferenceSeedingOptions
{
    /// <summary>
    /// On in every environment, Production included: this is reference data, not demo data.
    /// Turn it off only for diagnostics.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long an instance waits for another instance to finish seeding before startup fails.</summary>
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(60);
}

internal static class ReferenceSeedingExtensions
{
    /// <summary>
    /// Registers the runner for module reference seeders (<c>AddReferenceSeeder&lt;T&gt;</c>). The Host's
    /// <c>DatabaseStartupRunner</c> calls it after startup migrations (<c>AddServiceDeskDatabase</c>).
    /// With no seeders registered it does nothing and never opens a connection.
    /// </summary>
    public static IServiceCollection AddReferenceSeedingRunner(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<ReferenceSeedingOptions>()
            .Bind(configuration.GetSection("Seeding"))
            .Validate(o => o.LockTimeout > TimeSpan.Zero && o.LockTimeout.TotalMilliseconds <= int.MaxValue,
                "Seeding:LockTimeout must be positive and at most ~24 days.")
            .ValidateOnStart();
        services.TryAddSingleton<ReferenceSeedingRunner>();
        return services;
    }
}
