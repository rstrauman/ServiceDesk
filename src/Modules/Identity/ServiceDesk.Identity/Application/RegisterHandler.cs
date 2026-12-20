using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <param name="Email">Valid and trimmed (<see cref="AccountInput"/>).</param>
/// <param name="Password">12–128 characters, not only whitespace (D-015). Never logged, never stored, hashed exactly once.</param>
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

    /// <summary>
    /// An existing unverified, active account: the newest registration's password and display name replaced the old
    /// ones, the security stamp was rotated (older links stop working), and a fresh <c>VerifyEmail</c> was queued (D-054).
    /// </summary>
    RegistrationReplaced,

    /// <summary>An existing verified or deactivated account: <c>AccountAlreadyExists</c> was queued. Nothing changed.</summary>
    AlreadyExists,

    /// <summary>Identity refused input that <see cref="AccountInput"/> accepted: a bug, logged as an error. Nothing was queued.</summary>
    Rejected,
}

/// <summary>
/// Consumer self-registration (API_CONTRACTS §2 <c>register</c>, SECURITY §2.1, D-014, D-054 amended, D-055).
/// <list type="bullet">
/// <item>A new email gets a requester account (no organization, no roles, unconfirmed, active) and a verification link.</item>
/// <item>An existing unverified, active account: the newest registration wins. Its password hash and display name are
/// replaced, its security stamp rotated, and a fresh verification link is queued.</item>
/// <item>Any other existing account (verified, or deactivated) changes nothing and gets <c>AccountAlreadyExists</c>.</item>
/// </list>
/// <para>
/// No enumeration (SECURITY §2.2). On every path:
/// <list type="bullet">
/// <item>the endpoint returns the same empty <c>202</c>, even if Identity unexpectedly refuses the input
/// (<see cref="RegisterOutcome.Rejected"/>), so no failure can depend on whether the email exists;</item>
/// <item>the password is hashed exactly once: by <see cref="UserManager{TUser}.CreateAsync(TUser, string)"/> when
/// creating; for an unverified account, the hash it gets; otherwise a hash that is thrown away;</item>
/// <item>exactly one auth email is handed to Notifications, which may drop it under the D-055 per-address cap;</item>
/// <item>nothing is audit-logged (SECURITY §3 lists no registration event).</item>
/// </list>
/// </para>
/// <para>
/// Remaining database differences. Every path starts with the same email lookup (one SELECT) and ends with the same
/// Notifications work (an application lock, a count, and an INSERT unless the D-055 cap is reached). Then:
/// <list type="bullet">
/// <item>new email: Identity's user validation (a SELECT each for the email and the user name) and the user INSERT;</item>
/// <item>unverified account: one UPDATE;</item>
/// <item>verified or deactivated account: nothing more.</item>
/// </list>
/// Each is a few milliseconds against the password hash's tens to hundreds; we accept that rather than writing on
/// the read-only path. Token generation reads no data.
/// </para>
/// <para>
/// Concurrency. Registrations of one new email all pass the lookup, and only one INSERT can win (unique indexes on the
/// normalized email and user name). A loser, whether Identity's validator or the index catches it, has already hashed
/// its password; it drops its pending user and continues as an existing email with that hash, so it never hashes again.
/// Re-registrations of one unverified account each run one atomic UPDATE: the last one wins, and only its link works.
/// No path returns a 500.
/// </para>
/// </summary>
internal sealed partial class RegisterHandler(
    UserManager<User> users,
    DummyPasswordHash dummyHash,
    IIdentityUnitOfWork unitOfWork,
    IAuthEmailSender emailSender,
    AccountEmails emails,
    TimeProvider time,
    ILogger<RegisterHandler> logger)
{
    public async Task<RegisterOutcome> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var existing = await users.FindByEmailAsync(command.Email);
        string? passwordHash = null;
        if (existing is null)
        {
            var user = User.CreateRequester(command.Email, command.DisplayName, organizationId: null, time);
            var created = await TryCreateAsync(user, command.Password);
            if (created == CreateResult.Created)
            {
                await QueueVerificationAsync(user, cancellationToken);
                return RegisterOutcome.Created;
            }

            if (created == CreateResult.Rejected)
            {
                if (user.PasswordHash is null)
                {
                    HashDummy(command.Password);
                }

                return RegisterOutcome.Rejected;
            }

            // Lost a race with a concurrent registration of the same email. CreateAsync hashed the password before it
            // found the clash: keep that hash, so this request still hashes exactly once.
            passwordHash = user.PasswordHash;
            existing = await users.FindByEmailAsync(command.Email)
                ?? throw new InvalidOperationException("A duplicate account was reported, but no account has the email.");
        }

        return await RegisterExistingAsync(existing, command, passwordHash, cancellationToken);
    }

    private async Task<RegisterOutcome> RegisterExistingAsync(User user, RegisterCommand command, string? passwordHash, CancellationToken cancellationToken)
    {
        if (user is { EmailConfirmed: false, IsActive: true })
        {
            passwordHash ??= users.PasswordHasher.HashPassword(user, command.Password);
            var stamp = Guid.NewGuid().ToString();
            if (await unitOfWork.ReplaceUnverifiedRegistrationAsync(user.Id, passwordHash, command.DisplayName, stamp, cancellationToken))
            {
                user.SecurityStamp = stamp; // The token must carry the stamp just stored.
                await QueueVerificationAsync(user, cancellationToken);
                return RegisterOutcome.RegistrationReplaced;
            }

            // Verified or deactivated since the lookup: it is an existing account like any other. Already hashed.
        }
        else if (passwordHash is null)
        {
            HashDummy(command.Password);
        }

        await emailSender.QueueAsync(emails.AccountAlreadyExists(user), cancellationToken);
        return RegisterOutcome.AlreadyExists;
    }

    private async Task<CreateResult> TryCreateAsync(User user, string password)
    {
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, password);
        }
        catch (Exception e) when (unitOfWork.IsDuplicateUser(e))
        {
            unitOfWork.DiscardChanges();
            return CreateResult.Duplicate;
        }

        if (result.Succeeded)
        {
            return CreateResult.Created;
        }

        unitOfWork.DiscardChanges();
        var describer = users.ErrorDescriber;
        if (result.Errors.All(e => e.Code == describer.DuplicateEmail(string.Empty).Code || e.Code == describer.DuplicateUserName(string.Empty).Code))
        {
            return CreateResult.Duplicate;
        }

        // AccountInput applies Identity's rules first, so this is a bug. It must still not become a status only a new
        // email can produce (an enumeration oracle): the caller gets the usual 202. Codes only: a description can
        // quote the email.
        LogRejected(logger, string.Join(", ", result.Errors.Select(e => e.Code)));
        return CreateResult.Rejected;
    }

    private async Task QueueVerificationAsync(User user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await emailSender.QueueAsync(emails.VerifyEmail(user, token), cancellationToken);
    }

    /// <summary>The same work as hashing a new account's password; the result is thrown away.</summary>
    private void HashDummy(string password) => _ = users.PasswordHasher.HashPassword(dummyHash.User, password);

    [LoggerMessage(1, LogLevel.Error, "Registration input passed validation but Identity refused it ({ErrorCodes}); no account was created and the caller got 202.")]
    private static partial void LogRejected(ILogger logger, string errorCodes);

    private enum CreateResult
    {
        Created,
        Duplicate,
        Rejected,
    }
}
