using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <param name="Email">Valid and trimmed (<see cref="AccountInput"/>).</param>
/// <param name="Password">12–128 characters (D-015). Never logged, never stored, hashed exactly once.</param>
/// <param name="DisplayName">1–100 characters, trimmed.</param>
internal sealed record RegisterCommand(string Email, string Password, string DisplayName)
{
    public override string ToString() => "RegisterCommand { }";
}

/// <summary>What a registration did; the endpoint answers <c>202</c> for every outcome, so the caller never sees it.</summary>
internal enum RegisterOutcome
{
    /// <summary>A new consumer account; a <c>VerifyEmail</c> link was queued.</summary>
    Created,

    /// <summary>An existing, unverified, active account: a fresh <c>VerifyEmail</c> link was queued (D-054). Nothing changed.</summary>
    VerificationResent,

    /// <summary>An existing verified (or deactivated) account: <c>AccountAlreadyExists</c> was queued. Nothing changed.</summary>
    AlreadyExists,
}

/// <summary>
/// Consumer self-registration (API_CONTRACTS §2 <c>register</c>, SECURITY §2.1, D-014, D-054). A new email gets a
/// requester account (no organization, no roles, unconfirmed, active) and a verification link. An existing email
/// changes nothing: an unverified, active account gets a fresh verification link (its password and display name
/// stay as they are); any other account gets <c>AccountAlreadyExists</c>.
/// <para>
/// No enumeration (SECURITY §2.2). On every path:
/// <list type="bullet">
/// <item>the endpoint returns the same empty <c>202</c>;</item>
/// <item>the password is hashed exactly once: by <see cref="UserManager{TUser}.CreateAsync(TUser, string)"/> when
/// creating, otherwise a throwaway hash of it for <see cref="DummyPasswordHash.User"/>;</item>
/// <item>exactly one auth email is queued, to the account's address;</item>
/// <item>nothing is audit-logged (SECURITY §3 lists no registration event).</item>
/// </list>
/// </para>
/// <para>
/// Remaining database difference: every path starts with the same email lookup (one SELECT) and ends with the same
/// email INSERT in <c>notifications</c>. Creating also runs Identity's user validation (a SELECT each for the email
/// and the user name) and the user INSERT, a few milliseconds against the password hash's tens to hundreds;
/// we accept that difference rather than writing on the other paths. Token generation reads no data on any path.
/// </para>
/// <para>
/// Concurrent registrations of one new email: all of them pass the lookup, and only one INSERT can win (unique
/// indexes on the normalized email and user name). A loser, whether Identity's validator or the index catches it,
/// has already hashed the password once; it drops its pending user and continues as an existing email, without
/// hashing again. No path returns a 500.
/// </para>
/// </summary>
internal sealed class RegisterHandler(
    UserManager<User> users,
    DummyPasswordHash dummyHash,
    IIdentityUnitOfWork unitOfWork,
    IAuthEmailSender emailSender,
    AccountEmails emails,
    TimeProvider time)
{
    public async Task<RegisterOutcome> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var existing = await users.FindByEmailAsync(command.Email);
        if (existing is null)
        {
            var user = User.CreateRequester(command.Email, command.DisplayName, organizationId: null, time);
            if (await TryCreateAsync(user, command.Password))
            {
                await QueueVerificationAsync(user, cancellationToken);
                return RegisterOutcome.Created;
            }

            // Lost a race with a concurrent registration of the same email; the password has been hashed already.
            existing = await users.FindByEmailAsync(command.Email)
                ?? throw new InvalidOperationException("A duplicate account was reported, but no account has the email.");
        }
        else
        {
            HashDummy(command.Password);
        }

        return await QueueForExistingAsync(existing, cancellationToken);
    }

    /// <returns><see langword="false"/> when another account already has the email or user name.</returns>
    private async Task<bool> TryCreateAsync(User user, string password)
    {
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, password);
        }
        catch (Exception e) when (unitOfWork.IsDuplicateUser(e))
        {
            unitOfWork.DiscardChanges();
            return false;
        }

        if (result.Succeeded)
        {
            return true;
        }

        var describer = users.ErrorDescriber;
        if (result.Errors.All(e => e.Code == describer.DuplicateEmail(string.Empty).Code || e.Code == describer.DuplicateUserName(string.Empty).Code))
        {
            unitOfWork.DiscardChanges();
            return false;
        }

        // The input was validated against the same rules first, so this is a bug, not a user error. Codes only: an
        // Identity error description can quote the email.
        throw new InvalidOperationException(
            "Creating the account failed: " + string.Join(", ", result.Errors.Select(e => e.Code)));
    }

    private async Task<RegisterOutcome> QueueForExistingAsync(User user, CancellationToken cancellationToken)
    {
        if (user is { EmailConfirmed: false, IsActive: true })
        {
            await QueueVerificationAsync(user, cancellationToken);
            return RegisterOutcome.VerificationResent;
        }

        await emailSender.QueueAsync(emails.AccountAlreadyExists(user), cancellationToken);
        return RegisterOutcome.AlreadyExists;
    }

    private async Task QueueVerificationAsync(User user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await emailSender.QueueAsync(emails.VerifyEmail(user, token), cancellationToken);
    }

    /// <summary>The same work as hashing a new account's password; the result is thrown away.</summary>
    private void HashDummy(string password) => _ = users.PasswordHasher.HashPassword(dummyHash.User, password);
}
