using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure.Secrets;
using ServiceDesk.SharedKernel.Seeding;

namespace ServiceDesk.Identity.Infrastructure.Seeding;

/// <summary>
/// Creates the first Admin from <c>Seeding:Admin</c> when no user holds the Admin role (D-047, SECURITY §5). Runs on
/// every startup, in every environment, after <see cref="RolesSeeder"/>.
/// <list type="bullet">
/// <item>A password in a configuration file (<c>appsettings*.json</c>) stops startup, whether or not an admin exists.</item>
/// <item>An admin exists: nothing to do.</item>
/// <item>No password configured: a warning, and the app starts without an admin.</item>
/// <item>The password must pass the Identity validators (12–128 characters); otherwise startup stops.</item>
/// <item>The email belongs to an existing user who isn't an Admin: a warning, and that user is left unchanged.</item>
/// <item>Otherwise: a Staff user with a confirmed email and the Admin role, in one transaction.</item>
/// </list>
/// The password, the email and Identity's error descriptions are never logged or put in an exception message.
/// </summary>
internal sealed partial class FirstAdminSeeder(
    IConfiguration configuration,
    IdentityDbContext db,
    UserManager<User> users,
    TimeProvider time,
    ILogger<FirstAdminSeeder> logger) : IReferenceSeeder
{
    public const string SeederName = "Identity.FirstAdmin";

    public string Name => SeederName;

    public int Order => IdentitySeedOrder.FirstAdmin;

    /// <summary>Where user-secrets live; replaceable for tests.</summary>
    internal string? UserSecretsRoot { get; init; } = ConfigurationOrigins.DefaultUserSecretsRoot();

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        try
        {
            await SeedCoreAsync(cancellationToken);
        }
        catch (FirstAdminConfigurationException ex)
        {
            // The runner logs exception type names only, so the reason (which holds no value) is logged here.
            LogRefused(ex.Message);
            throw;
        }
    }

    private async Task SeedCoreAsync(CancellationToken cancellationToken)
    {
        var settings = FirstAdminSettings.Read(configuration, UserSecretsRoot);

        if (await AdminExistsAsync(cancellationToken))
        {
            if (settings is null)
            {
                LogAdminExists();
            }
            else
            {
                LogAdminExistsSettingsIgnored();
            }

            return;
        }

        if (settings is null)
        {
            LogNotConfigured();
            return;
        }

        var admin = await PrepareAsync(settings);
        if (await users.FindByEmailAsync(admin.Email!) is { } existing)
        {
            LogEmailBelongsToNonAdmin(existing.Id);
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Check(await users.CreateAsync(admin, settings.RevealPassword()), "Creating the first admin");
        Check(await users.AddToRoleAsync(admin, nameof(StaffRole.Admin)), "Giving the first admin the Admin role");
        await transaction.CommitAsync(cancellationToken);
        LogCreated(admin.Id);
    }

    private async Task<bool> AdminExistsAsync(CancellationToken cancellationToken)
    {
        var adminRole = users.NormalizeName(nameof(StaffRole.Admin));
        var adminRoleId = await db.Roles.Where(r => r.NormalizedName == adminRole).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"The Admin role is missing; the {RolesSeeder.SeederName} seeder must run first.");
        return await db.UserRoles.AnyAsync(ur => ur.RoleId == adminRoleId, cancellationToken);
    }

    /// <summary>The admin to create, after checking the settings and the password against the Identity validators.</summary>
    private async Task<User> PrepareAsync(FirstAdminSettings settings)
    {
        settings.EnsureComplete();

        User admin;
        try
        {
            admin = User.CreateStaff(settings.Email!, settings.DisplayName!, time);
        }
        catch (ArgumentException)
        {
            throw new FirstAdminConfigurationException(
                $"{FirstAdminSettings.EmailKey} must be at most {User.EmailMaxLength} characters and "
                + $"{FirstAdminSettings.DisplayNameKey} at most {User.DisplayNameMaxLength}.");
        }

        admin.EmailConfirmed = true;

        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, admin, settings.RevealPassword());
            errors.AddRange(result.Errors.Select(e => e.Code));
        }

        return errors.Count == 0
            ? admin
            : throw new FirstAdminConfigurationException(
                $"{FirstAdminSettings.PasswordKey} does not meet the password policy "
                + $"({CredentialPolicy.PasswordMinLength}–{CredentialPolicy.PasswordMaxLength} characters): {string.Join(", ", errors)}.");
    }

    /// <summary>Error codes only: Identity's descriptions can repeat the email.</summary>
    private static void Check(IdentityResult result, string step)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"{step} failed: {string.Join(", ", result.Errors.Select(e => e.Code))}.");
        }
    }

    [LoggerMessage(1, LogLevel.Debug, "An Admin exists; no first admin to seed.")]
    private partial void LogAdminExists();

    [LoggerMessage(2, LogLevel.Information, "An Admin exists, so Seeding:Admin is ignored. Remove Seeding:Admin:Password from the environment or user-secrets.")]
    private partial void LogAdminExistsSettingsIgnored();

    [LoggerMessage(3, LogLevel.Warning, "No user holds the Admin role and Seeding:Admin:Password is not set, so no admin was created. "
        + "Set Seeding:Admin:Email, Seeding:Admin:DisplayName and Seeding:Admin:Password (environment variables or user-secrets) and restart.")]
    private partial void LogNotConfigured();

    [LoggerMessage(4, LogLevel.Warning, "Seeding:Admin:Email belongs to existing user {UserId}, who is not an Admin. The user was left unchanged and no admin was created.")]
    private partial void LogEmailBelongsToNonAdmin(Guid userId);

    [LoggerMessage(5, LogLevel.Information, "Created the first admin, user {UserId}.")]
    private partial void LogCreated(Guid userId);

    [LoggerMessage(6, LogLevel.Critical, "First-admin seeding refused, startup stops: {Reason}")]
    private partial void LogRefused(string reason);
}
