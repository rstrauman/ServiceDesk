using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure.Sessions;

namespace ServiceDesk.Identity.Tests.Application;

/// <summary>B-012 AC 1, 2, 4 (SECURITY §1, §2.2; D-015, D-022, D-050) as the module configures them.</summary>
public sealed class SessionPolicyTests : IDisposable
{
    private readonly ServiceProvider _services = IdentityServices.Build();

    private CookieAuthenticationOptions Cookie =>
        _services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);

    [Fact]
    public void B012_the_session_cookie_is_host_prefixed_httponly_secure_strict_with_path_root_and_no_domain()
    {
        var cookie = Cookie.Cookie;

        Assert.Equal("__Host-sd-session", cookie.Name);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/", cookie.Path);
        Assert.Null(cookie.Domain);
    }

    [Fact]
    public void D015_sessions_slide_over_8_hours_and_remember_me_lasts_14_days()
    {
        Assert.Equal(TimeSpan.FromHours(8), Cookie.ExpireTimeSpan);
        Assert.True(Cookie.SlidingExpiration);
        Assert.Equal(TimeSpan.FromDays(14), SessionPolicy.RememberMeLifetime);
    }

    [Fact]
    public void D015_the_security_stamp_is_revalidated_at_least_every_5_minutes_keeping_the_session_id()
    {
        var options = _services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;

        Assert.InRange(options.ValidationInterval, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(5));
        Assert.NotNull(Cookie.Events.OnValidatePrincipal);
        Assert.NotNull(options.OnRefreshingPrincipal);
    }

    [Fact]
    public async Task B012_a_refreshed_principal_keeps_the_session_id_claim()
    {
        var options = _services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;
        var current = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u"), new Claim(SessionPolicy.SessionIdClaimType, "ab12")], "Identity.Application"));
        var refreshed = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u")], "Identity.Application"));

        await options.OnRefreshingPrincipal!(new SecurityStampRefreshingPrincipalContext { CurrentPrincipal = current, NewPrincipal = refreshed });

        Assert.Equal("ab12", Assert.Single(refreshed.FindAll(SessionPolicy.SessionIdClaimType)).Value);
    }

    [Fact]
    public void D053_a_session_ends_30_days_after_sign_in_and_its_cookie_never_outlives_it()
    {
        Assert.Equal(TimeSpan.FromDays(30), SessionPolicy.AbsoluteLifetime);
        Assert.IsType<SessionLifetimeCookieManager>(Cookie.CookieManager);
    }

    [Fact]
    public async Task B012_no_session_is_401_unauthenticated_and_never_a_redirect()
    {
        var context = await RedirectAsync((events, ctx) => events.RedirectToLogin(ctx));

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("Location"));
        Assert.Equal("unauthenticated", Code(context));
    }

    [Fact]
    public async Task B012_a_refused_session_is_403_forbidden_and_never_a_redirect()
    {
        var context = await RedirectAsync((events, ctx) => events.RedirectToAccessDenied(ctx));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("Location"));
        Assert.Equal("forbidden", Code(context));
    }

    [Fact]
    public void B012_an_unconfirmed_email_cannot_sign_in() =>
        Assert.True(_services.GetRequiredService<IOptions<IdentityOptions>>().Value.SignIn.RequireConfirmedEmail);

    [Fact]
    public void D050_the_key_ring_has_a_fixed_application_name() =>
        Assert.Equal("ServiceDesk", _services.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);

    [Fact]
    public void B012_the_dummy_hash_is_made_once_and_matches_no_password()
    {
        using var scope = _services.CreateScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var dummy = _services.GetRequiredService<DummyPasswordHash>();

        var hash = dummy.GetHash(hasher);

        Assert.Same(hash, dummy.GetHash(hasher));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(dummy.User, hash, string.Empty));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(dummy.User, hash, "Correct-Horse-Battery-12"));

        // A real hash, so verifying it costs what a real verification does.
        Assert.Equal(new PasswordHasher<User>().HashPassword(dummy.User, "x").Length, hash.Length);
    }

    public void Dispose() => _services.Dispose();

    private async Task<DefaultHttpContext> RedirectAsync(Func<CookieAuthenticationEvents, RedirectContext<CookieAuthenticationOptions>, Task> redirect)
    {
        var context = new DefaultHttpContext { RequestServices = _services };
        context.Response.Body = new MemoryStream();
        var scheme = new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler));
        var redirectContext = new RedirectContext<CookieAuthenticationOptions>(context, scheme, Cookie, new AuthenticationProperties(), "/Account/Login");
        await redirect(Cookie.Events, redirectContext);
        return context;
    }

    private static string? Code(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        using var json = JsonDocument.Parse(context.Response.Body);
        return json.RootElement.GetProperty("code").GetString();
    }
}
