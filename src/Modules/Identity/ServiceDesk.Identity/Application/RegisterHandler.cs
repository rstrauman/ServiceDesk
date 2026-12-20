using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <param name="Email">Valid and trimmed (<see cref="AccountInput"/>).</param>
/// <param name="DisplayName">1–100 characters, trimmed.</param>
internal sealed record RegisterCommand(string Email, string DisplayName);

/// <summary>What a registration did; the endpoint answers <c>202</c> for every outcome, so the caller never sees it.</summary>
internal enum RegisterOutcome
{
    /// <summary>A new consumer account without a password; a <c>VerifyEmail</c> link was queued.</summary>
    Created,

    /// <summary>An existing unverified, active account: its display name was updated and a fresh <c>VerifyEmail</c> queued.</summary>
    VerificationResent,

    /// <summary>An existing verified or deactivated account: <c>AccountAlreadyExists</c> was queued. Nothing changed.</summary>
    AlreadyExists,

    /// <summary>Identity refused input that <see cref="AccountInput"/> accepted: a bug, logged as an error. Nothing was queued.</summary>
    Rejected,
}

/// <summary>
/// Consumer self-registration (API_CONTRACTS §2 <c>register</c>, SECURITY §2.1, D-014, D-054, D-055). There is no
/// password at registration (D-054): the password is set on the emailed link (<see cref="VerifyEmailHandler"/>), so
/// whoever registers an address can never choose the credential its owner will use.
/// <list type="bullet">
/// <item>A new email gets a requester account with no password (no organization, no roles, unconfirmed, active) and
/// a verification link.</item>
/// <item>An existing unverified, active account takes the newest display name (it isn't a credential) and gets a fresh
/// link. Its password (none) and security stamp are untouched, so earlier links keep working until they expire.</item>
/// <item>A verified or deactivated account changes nothing and gets <c>AccountAlreadyExists</c>.</item>
/// </list>
/// <para>
/// No enumeration (SECURITY §2.2): the endpoint returns the same empty <c>202</c> on every path, even if Identity
/// unexpectedly refuses the input (<see cref="RegisterOutcome.Rejected"/>); exactly one auth email is handed to
/// Notifications, which may drop it under the D-055 per-address cap; nothing is hashed and nothing is audit-logged
/// (SECURITY §3 lists no registration event).
/// </para>
/// <para>
/// Remaining database differences. Every path starts with the same email lookup (one SELECT) and ends with the same
/// Notifications work (an application lock, a count, and an INSERT unless the D-055 cap is reached). In between:
/// <list type="bullet">
/// <item>existing account, whatever its state: one UPDATE of the display name, which matches no row for a verified or
/// deactivated account, so the verified and unverified paths run the same statements;</item>
/// <item>new email: Identity's user validation (a SELECT each for the email and the user name) and the user INSERT.</item>
/// </list>
/// With no password hash left to dwarf it, that difference is a few milliseconds of database work against the same
/// network round trip and email queueing; the per-IP rate limit and the per-address email cap bound how often anyone
/// can sample it.
/// </para>
/// <para>
/// Concurrency: registrations of one new email all pass the lookup, and only one INSERT can win (unique indexes on the
/// normalized email and user name). A loser, whether Identity's validator or the index catches it, drops its pending
/// user and continues as an existing email. No path returns a 500.
/// </para>
/// </summary>
internal sealed partial class RegisterHandler(
    UserManager<User> users,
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
        if (existing is null)
        {
            var user = User.CreateRequester(command.Email, command.DisplayName, organizationId: null, time);
            switch (await TryCreateAsync(user))
            {
                case CreateResult.Created:
                    await QueueVerificationAsync(user, cancellationToken);
                    return RegisterOutcome.Created;
                case CreateResult.Rejected:
                    return RegisterOutcome.Rejected;
            }

            // Lost a race with a concurrent registration of the same email: it is an existing email now.
            existing = await users.FindByEmailAsync(command.Email)
                ?? throw new InvalidOperationException("A duplicate account was reported, but no account has the email.");
        }

        // The same UPDATE for every existing account; it changes only an unverified, active one.
        if (await unitOfWork.UpdateUnverifiedDisplayNameAsync(existing.Id, command.DisplayName, cancellationToken))
        {
            await QueueVerificationAsync(existing, cancellationToken);
            return RegisterOutcome.VerificationResent;
        }

        await emailSender.QueueAsync(emails.AccountAlreadyExists(existing), cancellationToken);
        return RegisterOutcome.AlreadyExists;
    }

    /// <summary>Creates the user without a password (<c>PasswordHash</c> stays null).</summary>
    private async Task<CreateResult> TryCreateAsync(User user)
    {
        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user);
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

    /// <summary>The token is bound to the account's current security stamp, which registration never changes.</summary>
    private async Task QueueVerificationAsync(User user, CancellationToken cancellationToken)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await emailSender.QueueAsync(emails.VerifyEmail(user, token), cancellationToken);
    }

    [LoggerMessage(1, LogLevel.Error, "Registration input passed validation but Identity refused it ({ErrorCodes}); no account was created and the caller got 202.")]
    private static partial void LogRejected(ILogger logger, string errorCodes);

    private enum CreateResult
    {
        Created,
        Duplicate,
        Rejected,
    }
}
