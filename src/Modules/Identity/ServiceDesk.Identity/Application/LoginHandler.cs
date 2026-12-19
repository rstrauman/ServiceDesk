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
/// No enumeration by timing or by error:
/// <list type="bullet">
/// <item>Every attempt with a usable password costs one password-hash verification, against the account's hash or,
/// when there is none to check (unknown email, locked out, no password set), against a dummy hash. A password that is
/// empty or over <see cref="CredentialPolicy.PasswordMaxLength"/> characters is a failed attempt like any other, but
/// is never hashed, so a huge password can't buy expensive hashing.</item>
/// <item>Every failure costs the same database work: the user lookup, then one transaction with the same statements
/// (<see cref="IIdentityUnitOfWork.SaveFailedLoginAsync"/>).</item>
/// <item>The failure count is changed by one atomic UPDATE, never through the loaded entity, so concurrent attempts on
/// one account can't conflict: no retry, and no 500 that only an existing account could produce.</item>
/// </list>
/// </para>
/// <para>
/// Known limit (check, then act): the lockout is read before the password is checked. Attempts on one account that
/// run at the same moment all pass that check, so a burst can have a few passwords verified (and a right one among
/// them accepted) after the failure that locks the account. The count itself is exact: the UPDATE counts only while the
/// account is not locked out, so the account locks exactly once. A locking read on every attempt would serialize
/// sign-ins and cost a round trip only an existing account pays; the per-client <c>auth-login</c> rate limit
/// (SECURITY §5) bounds the burst instead.
/// </para>
/// </summary>
internal sealed class LoginHandler(
    UserManager<User> users,
    SignInManager<User> signInManager,
    DummyPasswordHash dummyHash,
    IAuthAuditWriter audit,
    IIdentityUnitOfWork unitOfWork)
{
    /// <returns>The signed-in user, or <see langword="null"/> for any failure.</returns>
    public async Task<User?> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var email = command.Email?.Trim() ?? string.Empty;
        var password = command.Password ?? string.Empty;
        var passwordIsUsable = password.Length is > 0 and <= CredentialPolicy.PasswordMaxLength;
        var ip = command.IpAddress;
        var policy = new LockoutPolicy(users.Options.Lockout.MaxFailedAccessAttempts, users.Options.Lockout.DefaultLockoutTimeSpan);

        var user = email.Length is > 0 and <= User.EmailMaxLength ? await users.FindByEmailAsync(email) : null;
        if (user is null)
        {
            VerifyDummy(password, passwordIsUsable);
            await unitOfWork.SaveFailedLoginAsync(null, policy, _ => audit.LoginFailedForUnknownEmail(email, ip), cancellationToken);
            return null;
        }

        if (await users.IsLockedOutAsync(user))
        {
            // Not counted again (the UPDATE skips a locked-out account): the lockout runs its 15 minutes from the
            // attempt that caused it.
            VerifyDummy(password, passwordIsUsable);
            await unitOfWork.SaveFailedLoginAsync(user.Id, policy, _ => audit.LoginFailed(Id(user), ip), cancellationToken);
            return null;
        }

        if (!passwordIsUsable || !await CheckPasswordAsync(user, password))
        {
            // Counted (5 → 15-minute lockout) and audited, with the lockout if this attempt caused it.
            await unitOfWork.SaveFailedLoginAsync(
                user.Id,
                policy,
                lockedNow =>
                {
                    audit.LoginFailed(Id(user), ip);
                    if (lockedNow)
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
            await unitOfWork.SaveFailedLoginAsync(null, policy, _ => audit.LoginFailed(Id(user), ip), cancellationToken);
            return null;
        }

        audit.LoginSucceeded(Id(user), ip);
        await unitOfWork.SaveLoginAsync(user.Id, cancellationToken);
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
