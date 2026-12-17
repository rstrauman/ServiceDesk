using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.Identity.Infrastructure.Seeding;

/// <summary>Seeder order within Identity: roles before the first admin, who needs the Admin role.</summary>
internal static class IdentitySeedOrder
{
    public const int Roles = 100;
    public const int FirstAdmin = 110;
}

/// <summary>Creates the staff roles <c>Agent</c>, <c>TeamLead</c> and <c>Admin</c> (DATABASE §2) when missing. Idempotent.</summary>
internal sealed partial class RolesSeeder(RoleManager<IdentityRole<Guid>> roles, ILogger<RolesSeeder> logger) : IReferenceSeeder
{
    public const string SeederName = "Identity.Roles";

    public string Name => SeederName;

    public int Order => IdentitySeedOrder.Roles;

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var created = 0;
        foreach (var role in Enum.GetNames<StaffRole>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await roles.RoleExistsAsync(role))
            {
                continue;
            }

            var result = await roles.CreateAsync(new IdentityRole<Guid>(role));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Creating role {role} failed: {string.Join(", ", result.Errors.Select(e => e.Code))}.");
            }

            created++;
        }

        LogSeeded(created);
    }

    [LoggerMessage(1, LogLevel.Information, "Identity roles seeded: {Created} created.")]
    private partial void LogSeeded(int created);
}
