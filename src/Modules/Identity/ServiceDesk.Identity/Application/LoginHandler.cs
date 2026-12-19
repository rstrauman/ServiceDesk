using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.Identity.Application;

/// <param name="Email">As typed; trimmed here.</param>
/// <param name="Password">Never logged, never stored, and never hashed unless it has 1–128 characters.</param>
/// <param name="IpAddress">The caller's address, for the audit log.</param>
internal sealed record LoginCommand(string? Email, string? Password, IPAddress? IpAddress);

/// <summary>
/// Checks a sign-in attempt (API_CONTRACTS §2 <c>login</c>, SECURITY §2.2, §3). The caller only learns whether it
/// succeeded: unknown email, wrong password, unconfirmed email, deactivated account and lockout all return
/// <see langword="null"/>, and each is audit-logged.
/// <para>
/// No enumeration by timing:
/// <list type="bullet">
/// <item>Every attempt with a usable password costs one password-hash verification, against the account's hash or,
/// when there is none to check (unknown email, locked out, no password set), against a dummy hash. A password that is
/// empty or over <see cref="CredentialPolicy.PasswordMaxLength"/> characters is a failed attempt like any other, but
/// is never hashed, so a huge password can't buy expensive hashing.</item>
/// <item>Every failure costs the same database work: the user lookup, then one save. A wrong password's failed-attempt
/// count is changed on the entity (<see cref="User.RecordFailedLogin"/>) and saved with the audit entry, not through
/// <c>UserManager.AccessFailedAsync</c>, which would save on its own and run the user validators' lookups first.</item>
/// </list>
/// </para>
/// <para>
/// Known limit (check, then act): the lockout is read before the password is checked, and counted when the attempt
/// is saved. Attempts on one account that run at the same moment all pass the check, so a burst can try a few
/// passwords past the fifth failure before the lockout is saved. Each one is still counted (a concurrency conflict is
/// retried on fresh values) and the account still locks. A locking read on every attempt would serialize sign-ins and
/// cost a round trip that only an existing account pays; the per-client <c>auth-login</c> rate limit (SECURITY §5)
/// bounds the burst instead.
/// </para>
/// </summary>
internal sealed class LoginHandler(
    UserManager<User> users,
    SignInManager<User> signInManager,
    DummyPasswordHash dummyHash,
    IAuthAuditWriter audit,
    IIdentityUnitOfWork unitOfWork,
    TimeProvider time)
{
    /// <summary>Saves tried before the last one, which fails loudly, when concurrent attempts change the same account.</summary>
    private const int _maxConcurrencyAttempts = 3;

    /// <returns>The signed-in user, or <see langword="null"/> for any failure.</returns>
    public async Task<User?> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var email = command.Email?.Trim() ?? string.Empty;
        var password = command.Password ?? string.Empty;
        var passwordIsUsable = password.Length is > 0 and <= CredentialPolicy.PasswordMaxLength;
        var ip = command.IpAddress;

        var user = email.Length is > 0 and <= User.EmailMaxLength ? await users.FindByEmailAsync(email) : null;
        if (user is null)
        {
            VerifyDummy(password, passwordIsUsable);
            audit.LoginFailedForUnknownEmail(email, ip);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (await users.IsLockedOutAsync(user))
        {
            // Not counted again: the lockout runs its 15 minutes from the attempt that caused it.
            VerifyDummy(password, passwordIsUsable);
            audit.LoginFailed(Id(user), ip);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (!passwordIsUsable || !await CheckPasswordAsync(user, password))
        {
            // Counted (5 → 15-minute lockout) and audited, with the lockout if this attempt caused it. On a
            // concurrency conflict it is counted again on top of the other attempt, so parallel guesses can't skip
            // the lockout, and a race never turns into a different response.
            await SaveWithRetryAsync(
                async () =>
                {
                    user.RecordFailedLogin(users.Options.Lockout.MaxFailedAccessAttempts, users.Options.Lockout.DefaultLockoutTimeSpan, time);
                    audit.LoginFailed(Id(user), ip);
                    if (await users.IsLockedOutAsync(user))
                    {
                        audit.LockedOut(Id(user), ip);
                    }
                },
                cancellationToken);
            return null;
        }

        // The password is right, but the account may not sign in (email not confirmed, deactivated). Not counted
        // towards lockout, and the same response as a wrong password.
        if (!await signInManager.CanSignInAsync(user))
        {
            audit.LoginFailed(Id(user), ip);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        await SaveWithRetryAsync(
            () =>
            {
                user.RecordLogin(time);
                audit.LoginSucceeded(Id(user), ip);
                return Task.CompletedTask;
            },
            cancellationToken);
        return user;
    }

    private static UserId Id(User user) => new(user.Id);

    /// <summary>Verifies against the account's hash; an account without a password costs a dummy verification.</summary>
    private async Task<bool> CheckPasswordAsync(User user, string password)
    {
        if (user.PasswordHash is null)
        {
            VerifyDummy(password, passwordIsUsable: true);
            return false;
        }

        return await users.CheckPasswordAsync(user, password);
    }

    private void VerifyDummy(string password, bool passwordIsUsable)
    {
        if (passwordIsUsable)
        {
            _ = users.PasswordHasher.VerifyHashedPassword(dummyHash.User, dummyHash.GetHash(users.PasswordHasher), password);
        }
    }

    /// <summary>
    /// Applies the change and saves it in one round trip. When another attempt saved the same account first, the
    /// change is applied again on the fresh values; the last try throws rather than lose it.
    /// </summary>
    private async Task SaveWithRetryAsync(Func<Task> apply, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt < _maxConcurrencyAttempts; attempt++)
        {
            await apply();
            if (await unitOfWork.TrySaveChangesAsync(cancellationToken))
            {
                return;
            }
        }

        await apply();
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// A hash of a random password, made once with the configured hasher, so a verification against it costs what a
/// real one does. Nothing can match it: the password is random and thrown away.
/// </summary>
internal sealed class DummyPasswordHash(TimeProvider time)
{
    private string? _hash;

    /// <summary>A user that exists only here, for the hasher's <c>user</c> argument.</summary>
    public User User { get; } = User.CreateStaff("nobody@invalid.invalid", "Nobody", time);

    public string GetHash(IPasswordHasher<User> hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        return LazyInitializer.EnsureInitialized(
            ref _hash,
            () => hasher.HashPassword(User, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
    }
}
