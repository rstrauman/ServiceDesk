using Microsoft.AspNetCore.Identity;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// The SECURITY §2.2 credential policy (D-015), applied to ASP.NET Core Identity once, here: 12–128 characters with
/// no composition rules (NIST SP 800-63B), lockout after 5 failures for 15 minutes (on for new users), unique email,
/// user names (the email) limited to the characters of an ASCII email address (D-049), and sign-in only with a
/// confirmed email.
/// </summary>
internal static class CredentialPolicy
{
    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;
    public const int MaxFailedAccessAttempts = 5;

    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    /// <summary>The name of the dedicated email-confirmation token provider (B-014); no other token uses it.</summary>
    public const string EmailConfirmationTokenProvider = "EmailConfirmation";

    /// <summary>How long an email verification link works (D-054). An expired link can be resent.</summary>
    public static readonly TimeSpan EmailVerificationTokenLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// The user name is the email (D-049): ASCII letters and digits, the RFC 5322 <c>atext</c> specials, <c>.</c> and
    /// <c>@</c>. Spaces and non-ASCII characters stay out.
    /// </summary>
    public const string UserNameCharacters =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789" + "!#$%&'*+-/=?^_`{|}~" + ".@";

    public static void Configure(IdentityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Password.RequiredLength = PasswordMinLength;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;

        options.Lockout.MaxFailedAccessAttempts = MaxFailedAccessAttempts;
        options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
        options.Lockout.AllowedForNewUsers = true;

        // A self-registered requester signs in only after verifying the email (SECURITY §2.1). The first admin and
        // invited users are created confirmed.
        options.SignIn.RequireConfirmedEmail = true;

        // Email confirmation tokens come from their own 24-hour provider (D-054), never the default one.
        options.Tokens.EmailConfirmationTokenProvider = EmailConfirmationTokenProvider;

        options.User.RequireUniqueEmail = true;
        options.User.AllowedUserNameCharacters = UserNameCharacters;
    }
}

/// <summary>Rejects passwords longer than <see cref="CredentialPolicy.PasswordMaxLength"/>; Identity only has a minimum.</summary>
internal sealed class MaximumLengthPasswordValidator : IPasswordValidator<User>
{
    public const string ErrorCode = "PasswordTooLong";

    public Task<IdentityResult> ValidateAsync(UserManager<User> manager, User user, string? password) =>
        Task.FromResult(password is { Length: > CredentialPolicy.PasswordMaxLength }
            ? IdentityResult.Failed(new IdentityError
            {
                Code = ErrorCode,
                Description = $"Passwords must be at most {CredentialPolicy.PasswordMaxLength} characters.",
            })
            : IdentityResult.Success);
}
