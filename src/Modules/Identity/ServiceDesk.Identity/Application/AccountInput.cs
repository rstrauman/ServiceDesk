using System.Net.Mail;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// Input rules for the anonymous account endpoints (B-014), checked from the input alone, before any database or
/// hashing work, so a validation error never depends on whether an account exists. Error keys are the camelCase
/// field names (API_CONTRACTS §1.3).
/// </summary>
internal static class AccountInput
{
    public const string EmailField = "email";
    public const string PasswordField = "password";
    public const string DisplayNameField = "displayName";

    /// <summary>
    /// A plain address (no display name, one <c>@</c>), at most <see cref="User.EmailMaxLength"/> characters, using
    /// only the characters a user name may have (D-049), so Identity never rejects it later.
    /// </summary>
    public static bool IsValidEmail(string? email) =>
        email is { Length: > 0 and <= User.EmailMaxLength }
        && email.Count(c => c == '@') == 1
        && email.All(c => CredentialPolicy.UserNameCharacters.Contains(c, StringComparison.Ordinal))
        && MailAddress.TryCreate(email, out var parsed)
        && string.Equals(parsed.Address, email, StringComparison.Ordinal)
        && parsed.Host.Length > 0
        && parsed.User.Length > 0;

    /// <summary>The trimmed email, or <see langword="null"/> when it is not valid.</summary>
    public static string? Email(string? email, IDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = email?.Trim();
        if (IsValidEmail(trimmed))
        {
            return trimmed;
        }

        errors[EmailField] = [$"Enter a valid email address of at most {User.EmailMaxLength} characters."];
        return null;
    }

    /// <summary>
    /// 12–128 characters (D-015), counted as typed: a password is never trimmed. A password of whitespace only is
    /// rejected too, because Identity's own validator rejects it (<c>PasswordTooShort</c>): whatever passes here must
    /// pass Identity, or a new email would fail where an existing one doesn't (B-014 review, B1).
    /// </summary>
    public static string? Password(string? password, IDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (password is { Length: >= CredentialPolicy.PasswordMinLength and <= CredentialPolicy.PasswordMaxLength }
            && !string.IsNullOrWhiteSpace(password))
        {
            return password;
        }

        errors[PasswordField] = [$"Passwords must be {CredentialPolicy.PasswordMinLength}–{CredentialPolicy.PasswordMaxLength} characters."];
        return null;
    }

    /// <summary>1–100 characters after trimming.</summary>
    public static string? DisplayName(string? displayName, IDictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = displayName?.Trim();
        if (trimmed is { Length: > 0 and <= User.DisplayNameMaxLength })
        {
            return trimmed;
        }

        errors[DisplayNameField] = [$"Display name must be 1–{User.DisplayNameMaxLength} characters."];
        return null;
    }
}
