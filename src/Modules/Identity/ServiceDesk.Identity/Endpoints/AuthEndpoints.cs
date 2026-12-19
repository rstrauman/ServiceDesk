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
/// <c>/api/auth</c>: sign in, sign out and the current user (API_CONTRACTS §2, SECURITY §1–§3). Login is anonymous
/// and rate-limited; <c>me</c> and <c>logout</c> need a session. There is no fallback authorization policy: each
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
