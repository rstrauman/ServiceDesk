using Microsoft.Extensions.Options;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Application;

/// <summary>
/// Renders the B-014 account emails (WORKFLOWS §5) through <see cref="EmailTemplate"/>, which HTML-encodes every
/// value. Links are built here from <c>App:PublicBaseUrl</c> only, never from request input. Each email goes to the
/// account's stored address. <c>VerifyEmail</c> greets with a neutral "Hi," (D-055): with the newest registration
/// winning, the stored name may be one an unverified stranger typed, and it must not reach the inbox owner.
/// <c>AccountAlreadyExists</c> uses the verified account's stored name, never what a registrant typed.
/// </summary>
internal sealed class AccountEmails(IOptions<AppOptions> app)
{
    private static readonly EmailTemplate _verifyEmail = new(
        nameof(AuthEmailKind.VerifyEmail),
        "Verify your email address",
        """
        Hi,

        Confirm your email address to finish creating your ServiceDesk account:

        {{Link}}

        This link expires in 24 hours. If it has expired, you can ask for a new one on the sign-in page.
        If you didn't create an account, you can ignore this email.
        """,
        """
        <p>Hi,</p>
        <p>Confirm your email address to finish creating your ServiceDesk account:</p>
        <p><a href="{{Link}}">Verify your email address</a></p>
        <p>Or copy this link into your browser: {{Link}}</p>
        <p>This link expires in 24 hours. If it has expired, you can ask for a new one on the sign-in page.
        If you didn't create an account, you can ignore this email.</p>
        """);

    private static readonly EmailTemplate _accountAlreadyExists = new(
        nameof(AuthEmailKind.AccountAlreadyExists),
        "Someone tried to create an account with your email",
        """
        Hi {{DisplayName}},

        Someone tried to create a ServiceDesk account with this email address, but it already has an account.

        If it was you, sign in here: {{LoginLink}}
        If you don't remember your password, choose "Forgot password" on the sign-in page.

        If it wasn't you, you can ignore this email. Nothing about your account has changed.
        """,
        """
        <p>Hi {{DisplayName}},</p>
        <p>Someone tried to create a ServiceDesk account with this email address, but it already has an account.</p>
        <p>If it was you, <a href="{{LoginLink}}">sign in</a>. If you don't remember your password, choose
        &quot;Forgot password&quot; on the sign-in page.</p>
        <p>If it wasn't you, you can ignore this email. Nothing about your account has changed.</p>
        """);

    /// <summary>The verification link: <c>{App:PublicBaseUrl}/verify-email?userId={id}&amp;token={token}</c>.</summary>
    public string VerificationLink(User user, string token)
    {
        ArgumentNullException.ThrowIfNull(user);
        return app.Value.Link($"verify-email?userId={user.Id}&token={Uri.EscapeDataString(token)}");
    }

    /// <param name="token">The raw base64url token; it goes into this email's bodies and nowhere else.</param>
    public AuthEmail VerifyEmail(User user, string token)
    {
        ArgumentNullException.ThrowIfNull(user);
        var content = _verifyEmail.Render(new Dictionary<string, string?> { ["Link"] = VerificationLink(user, token) });
        return AuthEmail.From(user.Email!, AuthEmailKind.VerifyEmail, content);
    }

    /// <summary>No token: it links to the sign-in page and mentions "Forgot password".</summary>
    public AuthEmail AccountAlreadyExists(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var content = _accountAlreadyExists.Render(new Dictionary<string, string?>
        {
            ["DisplayName"] = user.DisplayName,
            ["LoginLink"] = app.Value.Link("login"),
        });
        return AuthEmail.From(user.Email!, AuthEmailKind.AccountAlreadyExists, content);
    }
}
