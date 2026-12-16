using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ServiceDesk.SharedKernel.Seeding;

/// <summary>A reference seeder the Host's startup runner executes.</summary>
public sealed record ReferenceSeederRegistration(Type SeederType);

public static class ReferenceSeedingServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TSeeder"/> to run at startup (DATABASE §10). Call from <c>Add&lt;Name&gt;Module</c>.
    /// The seeder is transient and resolved from its own scope, so it may depend on scoped services such as
    /// the module DbContext. Registering the same type twice has no further effect.
    /// </summary>
    public static IServiceCollection AddReferenceSeeder<TSeeder>(this IServiceCollection services)
        where TSeeder : class, IReferenceSeeder
    {
        ArgumentNullException.ThrowIfNull(services);

        var alreadyRegistered = services.Any(d =>
            d.ServiceType == typeof(ReferenceSeederRegistration)
            && d.ImplementationInstance is ReferenceSeederRegistration r
            && r.SeederType == typeof(TSeeder));
        if (alreadyRegistered)
        {
            return services;
        }

        services.TryAddTransient<TSeeder>();
        return services.AddSingleton(new ReferenceSeederRegistration(typeof(TSeeder)));
    }
}
