using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <param name="UserId">From the link, as sent; anything that is not a GUID is an invalid link.</param>
/// <param name="Token">The raw token from the link. Never logged or stored.</param>
internal sealed record VerifyEmailCommand(string? UserId, string? Token)
{
    public override string ToString() => "VerifyEmailCommand { }";
}

/// <summary>
/// Confirms an email from the verification link (API_CONTRACTS §2 <c>verify-email</c>, D-054). The caller learns
/// only "valid" or "invalid": an unknown user, a deactivated account, and a malformed, tampered, expired or
/// another user's token are all the same failure. A valid token for an email that is already confirmed is a success
/// again (idempotent; it reveals nothing the link's holder doesn't know). It never signs anyone in, and nothing is
/// audit-logged (SECURITY §3 lists no verification event).
/// </summary>
internal sealed class VerifyEmailHandler(UserManager<User> users, IIdentityUnitOfWork unitOfWork)
{
    /// <returns><see langword="true"/> when the email is (now) confirmed.</returns>
    public async Task<bool> HandleAsync(VerifyEmailCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Guid.TryParse(command.UserId, out var id) || id == Guid.Empty || string.IsNullOrEmpty(command.Token))
        {
            return false;
        }

        var user = await users.FindByIdAsync(id.ToString());
        if (user is not { IsActive: true })
        {
            return false;
        }

        // Identity's email-confirmation check, through the dedicated 24-hour provider (CredentialPolicy).
        var valid = await users.VerifyUserTokenAsync(
            user, users.Options.Tokens.EmailConfirmationTokenProvider, UserManager<User>.ConfirmEmailTokenPurpose, command.Token);
        if (!valid)
        {
            return false;
        }

        if (!user.EmailConfirmed)
        {
            // One atomic UPDATE, not UserManager.ConfirmEmailAsync: a double click must not fail on the concurrency stamp.
            await unitOfWork.ConfirmEmailAsync(user.Id, cancellationToken);
        }

        return true;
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
