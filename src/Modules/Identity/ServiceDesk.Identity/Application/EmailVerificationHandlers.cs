using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <param name="UserId">From the link, as sent; anything that is not a GUID is an invalid link.</param>
/// <param name="Token">The raw token from the link. Never logged or stored.</param>
/// <param name="Password">Already valid (<see cref="AccountInput.Password"/>): 12–128 characters, not only whitespace.</param>
internal sealed record VerifyEmailCommand(string? UserId, string? Token, string Password)
{
    public override string ToString() => "VerifyEmailCommand { }";
}

/// <summary>
/// Finishes a registration from the emailed link (API_CONTRACTS §2 <c>verify-email</c>, D-054): proves the inbox
/// and sets the account's first password together. The caller learns only "done" or "invalid": an unknown user, a
/// verified or deactivated account, and a malformed, tampered, expired, used or another user's token are all the same
/// failure. It never signs anyone in, and nothing is audit-logged (SECURITY §3 lists no verification event).
/// <list type="number">
/// <item>The token is checked first, with no hashing: Identity's email-confirmation check through the dedicated
/// 24-hour provider, bound to the account's security stamp as loaded.</item>
/// <item>The password is hashed once.</item>
/// <item>One atomic UPDATE sets the hash, confirms the email and rotates the security stamp, but only if the stamp is
/// still the one the token was checked against (<see cref="IIdentityUnitOfWork.CompleteRegistrationAsync"/>). So every
/// link is single-use, two parallel uses of one link give one success, and a stamp change between the check and the
/// UPDATE makes it fail.</item>
/// </list>
/// Whoever registered the address, the password is chosen by whoever holds a valid link, that is, the inbox owner.
/// </summary>
internal sealed class VerifyEmailHandler(UserManager<User> users, IIdentityUnitOfWork unitOfWork)
{
    /// <returns><see langword="true"/> when the password is set and the email confirmed.</returns>
    public async Task<bool> HandleAsync(VerifyEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Guid.TryParse(command.UserId, out var id) || id == Guid.Empty || string.IsNullOrEmpty(command.Token))
        {
            return false;
        }

        var user = await users.FindByIdAsync(id.ToString());
        if (user is not { IsActive: true, EmailConfirmed: false } || string.IsNullOrEmpty(user.SecurityStamp))
        {
            return false;
        }

        var validatedStamp = user.SecurityStamp;
        var valid = await users.VerifyUserTokenAsync(
            user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<User>.ConfirmEmailTokenPurpose, command.Token);
        if (!valid)
        {
            return false;
        }

        var passwordHash = users.PasswordHasher.HashPassword(user, command.Password);
        return await unitOfWork.CompleteRegistrationAsync(user.Id, passwordHash, validatedStamp, cancellationToken);
    }
}

/// <param name="Email">Valid and trimmed (<see cref="AccountInput"/>).</param>
internal sealed record ResendVerificationCommand(string Email);

/// <summary>
/// Sends a fresh verification link (API_CONTRACTS §2 <c>resend-verification</c>, D-054), but only to an active
/// account whose email is not confirmed yet; for an unknown, verified or deactivated account it does nothing. The
/// endpoint answers <c>202</c> either way. There is no password, so no hashing on any path.
/// <para>
/// Remaining database difference: every path runs the same email lookup (one SELECT); only the resend path then
/// inserts the email into <c>notifications</c> (one INSERT, a few milliseconds). Sending nothing on the other paths is
/// what the contract asks for, so the INSERT can't be evened out without queueing mail that must not be sent.
/// </para>
/// </summary>
internal sealed class ResendVerificationHandler(UserManager<User> users, IAuthEmailSender emailSender, AccountEmails emails)
{
    /// <returns><see langword="true"/> when a link was queued (for tests; the caller never sees it).</returns>
    public async Task<bool> HandleAsync(ResendVerificationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var user = await users.FindByEmailAsync(command.Email);
        if (user is not { IsActive: true, EmailConfirmed: false })
        {
            return false;
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        await emailSender.QueueAsync(emails.VerifyEmail(user, token), cancellationToken);
        return true;
    }
}
