using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.Identity.Endpoints;

/// <summary>
/// The sign-in body (API_CONTRACTS §2). A missing or null email or password still binds (as null) and is a failed
/// sign-in like any other, never a different error.
/// </summary>
internal sealed record LoginRequest(string Email, string Password, bool RememberMe);

/// <summary>
/// The registration body (API_CONTRACTS §2, D-054): no password; it is set on the emailed link. A missing field binds
/// as null and is a validation error.
/// </summary>
internal sealed record RegisterRequest(string Email, string DisplayName);

/// <summary>
/// From the verification link, with the password the user chooses (D-054). <c>userId</c> is a GUID as a string:
/// anything else is an invalid link, not a binding error.
/// </summary>
internal sealed record VerifyEmailRequest(string UserId, string Token, string Password)
{
    public override string ToString() => "VerifyEmailRequest { }";
}

internal sealed record ResendVerificationRequest(string Email);

/// <summary>
/// <c>/api/auth</c>: sign in, sign out, the current user, and consumer registration with email verification
/// (API_CONTRACTS §2, SECURITY §1–§3). Login, register, verify-email and resend-verification are anonymous and
/// rate-limited, and none of the last three signs anyone in; <c>me</c> and <c>logout</c> need a session. There is no fallback authorization policy: each
/// group says what it needs (API_CONTRACTS §1.2).
/// </summary>
internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .WithMetadata(ReplacesSessionMetadata.Instance)
            .RequireRateLimiting(RateLimitPolicies.AuthLogin)
            .WithName("Login")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.AuthEmail)
            .WithName("Register")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // 400 is validation (password) or invalid-token; the validation schema covers both (errors is optional).
        auth.MapPost("/verify-email", VerifyEmailAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.AuthToken)
            .WithName("VerifyEmail")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/resend-verification", ResendVerificationAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.AuthEmail)
            .WithName("ResendVerification")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var session = auth.MapGroup(string.Empty).RequireAuthorization();

        session.MapGet("/me", MeAsync)
            .WithName("GetCurrentUser")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        session.MapPost("/logout", LogoutAsync)
            .WithName("Logout")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    private static async Task<Results<Ok<CurrentUser>, ProblemHttpResult>> LoginAsync(
        LoginRequest request,
        HttpContext http,
        LoginHandler login,
        IPreviousSession previousSession,
        CurrentUserQuery currentUser,
        SignInManager<User> signInManager,
        IAntiforgeryTokenIssuer xsrf,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        // A sign-in never continues the session the request arrived with, and ends it whatever the outcome (B-012).
        var hadSession = await previousSession.EndAsync(http, cancellationToken);

        var user = await login.HandleAsync(new LoginCommand(request.Email, request.Password, http.Connection.RemoteIpAddress), cancellationToken);
        if (user is null)
        {
            if (hadSession)
            {
                // Signed out now: clear the dead cookie, and give the SPA an anonymous XSRF token for its next try.
                await http.SignOutAsync(IdentityConstants.ApplicationScheme);
                xsrf.Reissue(http);
            }

            return ApiProblem.Create(ProblemCodes.InvalidCredentials);
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);
        var properties = new AuthenticationProperties { IsPersistent = request.RememberMe };
        if (request.RememberMe)
        {
            properties.ExpiresUtc = time.GetUtcNow().Add(SessionPolicy.RememberMeLifetime);
        }

        await http.SignInAsync(IdentityConstants.ApplicationScheme, principal, properties);

        // SignInAsync leaves HttpContext.User as it was. The XSRF token is bound to the user, so the new principal
        // must be in place before the token is reissued (API_CONTRACTS §1.2). Storing the session added its ID claim
        // to this principal (D-052).
        http.User = principal;
        xsrf.Reissue(http);

        return TypedResults.Ok(await currentUser.ForUserAsync(user, cancellationToken));
    }

    /// <summary>
    /// Always the same empty <c>202</c> for valid input, whether the email is new, verified or unverified (no
    /// enumeration); <c>400 validation</c> only from the input itself, before any lookup.
    /// </summary>
    private static async Task<Results<Accepted, ValidationProblem>> RegisterAsync(
        RegisterRequest request,
        RegisterHandler register,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var email = AccountInput.Email(request.Email, errors);
        var displayName = AccountInput.DisplayName(request.DisplayName, errors);
        if (email is null || displayName is null)
        {
            return ApiProblem.Validation(errors);
        }

        _ = await register.HandleAsync(new RegisterCommand(email, displayName), cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    /// <summary>
    /// <c>400 validation</c> on <c>password</c> from the input alone, before the link is looked at; then <c>204</c>
    /// when the password is set and the email confirmed, or one identical <c>400 invalid-token</c> for every failure.
    /// </summary>
    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> VerifyEmailAsync(
        VerifyEmailRequest request,
        VerifyEmailHandler verify,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (AccountInput.Password(request.Password, errors) is not { } password)
        {
            return ApiProblem.Validation(errors);
        }

        return await verify.HandleAsync(new VerifyEmailCommand(request.UserId, request.Token, password), cancellationToken)
            ? TypedResults.NoContent()
            : ApiProblem.Create(ProblemCodes.InvalidToken);
    }

    /// <summary>Always <c>202</c> for a well-formed email, whether or not a link was sent.</summary>
    private static async Task<Results<Accepted, ValidationProblem>> ResendVerificationAsync(
        ResendVerificationRequest request,
        ResendVerificationHandler resend,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (AccountInput.Email(request.Email, errors) is not { } email)
        {
            return ApiProblem.Validation(errors);
        }

        _ = await resend.HandleAsync(new ResendVerificationCommand(email), cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Results<Ok<CurrentUser>, ProblemHttpResult>> MeAsync(
        ClaimsPrincipal principal,
        CurrentUserQuery currentUser,
        CancellationToken cancellationToken) =>
        await currentUser.ForPrincipalAsync(principal, cancellationToken) is { } me
            ? TypedResults.Ok(me)
            : ApiProblem.Create(ProblemCodes.Unauthenticated);

    private static async Task<NoContent> LogoutAsync(
        HttpContext http,
        LogoutHandler logout,
        SignInManager<User> signInManager,
        IAntiforgeryTokenIssuer xsrf,
        CancellationToken cancellationToken)
    {
        await logout.HandleAsync(http.User, http.Connection.RemoteIpAddress, cancellationToken);

        // Deletes the server-side session (D-052): a copy of the cookie stops working at once.
        await signInManager.SignOutAsync();

        // Anonymous from here on, so the reissued XSRF token is an anonymous one (API_CONTRACTS §1.2).
        http.User = new ClaimsPrincipal(new ClaimsIdentity());
        xsrf.Reissue(http);

        return TypedResults.NoContent();
    }
}
