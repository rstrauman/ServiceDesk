using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Net.Http.Headers;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Outbox;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// B-012 backend AC 1, 4–7, 9 (API_CONTRACTS §2, SECURITY §1–§3): sign-in, sign-out and <c>/api/auth/me</c> through
/// HTTP on the real Program and a migrated test database.
/// </summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class AuthEndpointsTests(IdentityDatabase database) : IAsyncLifetime
{
    private const string _password = "Correct-Horse-Battery-12";
    private const string _wrongPassword = "Wrong-Horse-Battery-123";

    private static readonly string[] _meProperties = ["id", "email", "displayName", "kind", "roles", "organizationId", "teams"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync();
        foreach (var role in new[] { "Agent", "TeamLead", "Admin" })
        {
            await database.InsertRoleAsync(role);
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // --- AC 1: the session cookie -------------------------------------------------------------------------------

    [Fact]
    public async Task B012_session_cookie_is_host_prefixed_httponly_secure_strict_and_a_session_cookie()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync("agent@example.test", _password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Null(cookie.Domain.Value);
        Assert.Null(cookie.Expires); // Without "remember me" the browser drops it when it closes.
        Assert.Null(cookie.MaxAge);
    }

    [Fact]
    public async Task B012_remember_me_issues_a_persistent_cookie_for_14_days()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync("agent@example.test", _password, rememberMe: true);

        var cookie = Assert.Single(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        var expires = Assert.NotNull(cookie.Expires);
        var expected = TimeProvider.System.GetUtcNow().AddDays(14);
        Assert.InRange(expires, expected.AddMinutes(-2), expected.AddMinutes(2));
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
    }

    [Fact]
    public async Task B012_the_session_slides_and_expires_after_8_idle_hours()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Past half the 8 hours, a request renews the ticket for another 8 hours from now.
        clock.Advance(TimeSpan.FromHours(5));
        using (var renewed = await browser.GetAsync("/api/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
            Assert.Contains(Browser.SetCookies(renewed), c => c.Name == Browser.SessionCookie);
        }

        clock.Advance(TimeSpan.FromHours(7));
        using (var stillIn = await browser.GetAsync("/api/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, stillIn.StatusCode);
        }

        clock.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));
        using var expired = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(expired, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task B012_deactivation_signs_the_user_out_at_the_next_revalidation()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        await database.ExecuteAsync("UPDATE [identity].Users SET IsActive = 0, DeactivatedAt = SYSUTCDATETIME() WHERE Id = @id", ("@id", id));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        using var response = await browser.GetAsync("/api/auth/me");

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        AssertSessionCookieCleared(response);
        Assert.Null(browser.Session);
    }

    [Fact]
    public async Task B012_revalidation_runs_at_least_every_5_minutes_and_keeps_an_active_session()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Still active: revalidation renews the cookie.
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using (var active = await browser.GetAsync("/api/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
            Assert.Contains(Browser.SetCookies(active), c => c.Name == Browser.SessionCookie && c.Value.Length > 0);
        }

        // A changed security stamp (password or role change, SECURITY §2.2) ends the session at the next check.
        await database.ExecuteAsync("UPDATE [identity].Users SET SecurityStamp = NEWID() WHERE Id = @id", ("@id", id));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using var stale = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(stale, HttpStatusCode.Unauthorized, "unauthenticated");
        AssertSessionCookieCleared(stale);
    }

    // --- AC 4 and 6: login and /me --------------------------------------------------------------------------------

    [Fact]
    public async Task B012_login_returns_the_me_shape_with_roles_and_active_teams_only()
    {
        var id = await database.InsertUserAsync("Lead@Example.test", displayName: "Lena Lead", passwordHash: Hash(_password));
        await database.AddToRoleAsync(id, "TeamLead");
        await database.AddToRoleAsync(id, "Agent");
        var network = await InsertTeamAsync("Network");
        var apps = await InsertTeamAsync("Applications");
        var retired = await InsertTeamAsync("Retired", isActive: false);
        await InsertMembershipAsync(network, id, isLead: true);
        await InsertMembershipAsync(apps, id, isLead: false);
        await InsertMembershipAsync(retired, id, isLead: true);
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var login = await browser.LoginAsync("lead@example.test", _password);
        using var me = await browser.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var loginBody = await JsonAsync(login);
        var meBody = await JsonAsync(me);
        Assert.Equal(meBody.ToJsonString(), loginBody.ToJsonString());

        Assert.Equal(_meProperties, meBody.AsObject().Select(p => p.Key));
        Assert.Equal(id.ToString(), meBody["id"]!.GetValue<string>());
        Assert.Equal("Lead@Example.test", meBody["email"]!.GetValue<string>());
        Assert.Equal("Lena Lead", meBody["displayName"]!.GetValue<string>());
        Assert.Equal("staff", meBody["kind"]!.GetValue<string>());
        Assert.Equal(["Agent", "TeamLead"], meBody["roles"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Null(meBody["organizationId"]); // Present (see the property list above) and null.
        Assert.Equal(
            $$"""[{"id":{{apps}},"name":"Applications","isLead":false},{"id":{{network}},"name":"Network","isLead":true}]""",
            meBody["teams"]!.ToJsonString());
        ProblemAssert.HasNoStore(login);
        ProblemAssert.HasNoStore(me);
    }

    [Fact]
    public async Task B012_me_for_a_requester_has_the_organization_and_no_roles_or_teams()
    {
        await database.InsertUserAsync("customer@example.test", kind: "Requester", organizationId: 42, displayName: "Cara Customer", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var login = await browser.LoginAsync("customer@example.test", _password);
        using var me = await browser.GetAsync("/api/auth/me");

        var body = await JsonAsync(me);
        Assert.Equal(_meProperties, body.AsObject().Select(p => p.Key));
        Assert.Equal("requester", body["kind"]!.GetValue<string>());
        Assert.Equal(42, body["organizationId"]!.GetValue<int>());
        Assert.Empty(body["roles"]!.AsArray());
        Assert.Empty(body["teams"]!.AsArray());
    }

    [Fact]
    public async Task B012_successful_login_sets_LastLoginAt_and_is_audited_with_the_client_ip()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var before = TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(-1);

        using var response = await browser.LoginAsync("agent@example.test", _password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lastLogin = await database.ScalarAsync<DateTime>("SELECT LastLoginAt FROM [identity].Users WHERE Id = @id", ("@id", id));
        Assert.InRange(lastLogin, before, TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(1));
        Assert.Equal(
            [$"LoginSucceeded {id} {id} 203.0.113.7"],
            await AuditAsync());
        AssertPasswordNotLogged(host, _password);
    }

    [Fact]
    public async Task B012_an_unverified_requester_cannot_sign_in()
    {
        var id = await database.InsertUserAsync("new@example.test", kind: "Requester", passwordHash: Hash(_password), emailConfirmed: false);
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync("new@example.test", _password);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        Assert.DoesNotContain(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        Assert.Equal([$"LoginFailed - {id} 203.0.113.7"], await AuditAsync());
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Id = @id", ("@id", id)));
    }

    [Fact]
    public async Task B012_every_failure_gets_an_identical_401_invalid_credentials()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await database.InsertUserAsync("new@example.test", kind: "Requester", passwordHash: Hash(_password), emailConfirmed: false);
        await database.InsertUserAsync("gone@example.test", isActive: false, passwordHash: Hash(_password));
        var locked = await database.InsertUserAsync("locked@example.test", passwordHash: Hash(_password));
        await database.ExecuteAsync("UPDATE [identity].Users SET LockoutEnd = DATEADD(minute, 10, SYSDATETIMEOFFSET()) WHERE Id = @id", ("@id", locked));
        await database.InsertUserAsync("nopassword@example.test");
        await using var host = new AuthHostFactory(database);

        (string Case, object Body)[] attempts =
        [
            ("unknown email", new { email = "nobody@example.test", password = _password, rememberMe = false }),
            ("wrong password", new { email = "agent@example.test", password = _wrongPassword, rememberMe = false }),
            ("unverified email", new { email = "new@example.test", password = _password, rememberMe = false }),
            ("deactivated account", new { email = "gone@example.test", password = _password, rememberMe = false }),
            ("locked out", new { email = "locked@example.test", password = _password, rememberMe = false }),
            ("no password set", new { email = "nopassword@example.test", password = _password, rememberMe = true }),
            ("empty password", new { email = "agent@example.test", password = string.Empty, rememberMe = false }),
            ("password over 128", new { email = "agent@example.test", password = new string('p', 129), rememberMe = false }),
            ("empty email", new { email = string.Empty, password = _password, rememberMe = false }),
            ("null fields", new { email = (string?)null, password = (string?)null, rememberMe = false }),
        ];

        string? expected = null;
        foreach (var (name, body) in attempts)
        {
            var browser = await new Browser(host.CreateRawClient()).StartAsync();
            using var response = await browser.PostAsync("/api/auth/login", body);

            await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
            var actual = await FingerprintAsync(response);
            expected ??= actual;
            Assert.True(expected == actual, $"'{name}' differs from '{attempts[0].Case}':\n{actual}\nvs\n{expected}");
        }

        Assert.Equal(attempts.Length, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE EventType = 'LoginFailed'"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE EventType <> 'LoginFailed'"));
        AssertPasswordNotLogged(host, _password);
        AssertPasswordNotLogged(host, _wrongPassword);
    }

    [Fact]
    public async Task B012_an_unknown_email_is_audited_with_its_keyed_hash_only()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync("Nobody@Example.test", _password);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        Assert.Equal(["LoginFailed - - 203.0.113.7"], await AuditAsync());
        var details = await database.ScalarAsync<string>("SELECT Details FROM [identity].AuthAuditLog");
        Assert.Matches("^\\{\"emailHmac\":\"[0-9a-f]{64}\"\\}$", details);
        Assert.DoesNotContain("nobody", details, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task B012_unknown_email_and_wrong_password_both_verify_a_password_hash()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);

        using (var unknown = await (await new Browser(host.CreateRawClient()).StartAsync()).LoginAsync("nobody@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        }

        Assert.Equal([_password.Length], calls.Verified);

        using (var wrong = await (await new Browser(host.CreateRawClient()).StartAsync()).LoginAsync("agent@example.test", _wrongPassword))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        Assert.Equal([_password.Length, _wrongPassword.Length], calls.Verified);
    }

    [Theory]
    [InlineData("agent@example.test", 129)]
    [InlineData("nobody@example.test", 129)]
    [InlineData("agent@example.test", 100_000)]
    [InlineData("agent@example.test", 0)]
    public async Task B012_a_password_over_128_characters_or_empty_is_never_hashed(string email, int length)
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync(email, new string('p', length));

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        Assert.Empty(calls.Verified);
        Assert.DoesNotContain(length, calls.Hashed);
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE EventType = 'LoginFailed'"));
    }

    [Fact]
    public async Task B012_lockout_after_5_failures_still_401_and_audited()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await browser.LoginAsync("agent@example.test", _wrongPassword);
            await ProblemAssert.IsProblemAsync(failed, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        var lockoutEnd = await database.ScalarAsync<DateTimeOffset>("SELECT LockoutEnd FROM [identity].Users WHERE Id = @id", ("@id", id));
        var expected = TimeProvider.System.GetUtcNow().AddMinutes(15);
        Assert.InRange(lockoutEnd, expected.AddMinutes(-1), expected.AddMinutes(1));

        // The right password during the lockout: the same response as any failure.
        using var locked = await browser.LoginAsync("agent@example.test", _password);
        await ProblemAssert.IsProblemAsync(locked, HttpStatusCode.Unauthorized, "invalid-credentials");
        Assert.DoesNotContain(Browser.SetCookies(locked), c => c.Name == Browser.SessionCookie);

        var failure = $"LoginFailed - {id} 203.0.113.7";
        Assert.Equal(
            [failure, failure, failure, failure, failure, $"LockedOut - {id} 203.0.113.7", failure],
            await AuditAsync());
    }

    [Fact]
    public async Task B012_login_is_rate_limited_per_ip()
    {
        await using var host = new AuthHostFactory(database, new() { ["RateLimiting:auth-login:PermitLimit"] = "2" });
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var allowed = await browser.LoginAsync("nobody@example.test", _password);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var limited = await browser.LoginAsync("nobody@example.test", _password);

        await ProblemAssert.IsProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate-limited");
        Assert.True(int.Parse(Assert.Single(limited.Headers.GetValues(HeaderNames.RetryAfter)), System.Globalization.CultureInfo.InvariantCulture) >= 1);
    }

    // --- AC 5: logout, AC 1: no redirects -------------------------------------------------------------------------

    [Fact]
    public async Task B012_logout_clears_the_session_and_me_is_401_afterwards()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var logout = await browser.PostAsync("/api/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        AssertSessionCookieCleared(logout);
        using var me = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(me, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task B012_logout_needs_the_xsrf_token()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var response = await browser.SendAsync(HttpMethod.Post, "/api/auth/logout");

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
        using var me = await browser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task B012_the_xsrf_token_is_reissued_after_login_and_logout_and_the_old_one_is_rejected()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var anonymousToken = browser.XsrfToken!;

        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            Assert.Contains(Browser.SetCookies(login), c => c.Name == XsrfTokens.RequestCookieName);
        }

        var signedInToken = browser.XsrfToken!;
        Assert.NotEqual(anonymousToken, signedInToken);

        // The anonymous token no longer passes once the user is signed in.
        using (var stale = await browser.PostAsync("/api/auth/logout", xsrf: anonymousToken))
        {
            await ProblemAssert.IsProblemAsync(stale, HttpStatusCode.BadRequest, "antiforgery-failed");
        }

        using (var logout = await browser.PostAsync("/api/auth/logout", xsrf: signedInToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
            Assert.Contains(Browser.SetCookies(logout), c => c.Name == XsrfTokens.RequestCookieName);
        }

        var signedOutToken = browser.XsrfToken!;
        Assert.NotEqual(signedInToken, signedOutToken);

        // The signed-in token no longer passes once the user is signed out; the new anonymous one does.
        var credentials = new { email = "agent@example.test", password = _password, rememberMe = false };
        using (var stale = await browser.PostAsync("/api/auth/login", credentials, xsrf: signedInToken))
        {
            await ProblemAssert.IsProblemAsync(stale, HttpStatusCode.BadRequest, "antiforgery-failed");
        }

        using var again = await browser.PostAsync("/api/auth/login", credentials, xsrf: signedOutToken);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task B012_me_and_logout_without_a_session_are_401_problem_details_never_a_redirect()
    {
        await using var host = new AuthHostFactory(database);
        var browser = new Browser(host.CreateRawClient());

        using var me = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(me, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Null(me.Headers.Location);
        ProblemAssert.HasNoStore(me);

        using var logout = await browser.PostAsync("/api/auth/logout");
        await ProblemAssert.IsProblemAsync(logout, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Null(logout.Headers.Location);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog"));
    }

    [Fact]
    public async Task B012_a_tampered_session_cookie_is_401()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var session = browser.Session!;
        browser.SetCookie(Browser.SessionCookie, session[..^4] + (session[^4..] == "AAAA" ? "BBBB" : "AAAA"));

        using var me = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(me, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    // --- AC 2: Data Protection keys in SQL Server -----------------------------------------------------------------

    [Fact]
    public async Task D050_keys_persist_in_the_database_and_a_second_host_accepts_the_session()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        string session;
        await using (var first = new AuthHostFactory(database))
        {
            var browser = await new Browser(first.CreateRawClient()).StartAsync();
            using var login = await browser.LoginAsync("agent@example.test", _password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            session = browser.Session!;
        }

        Assert.True(await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].DataProtectionKeys WHERE Xml LIKE '%<key %'") >= 1);

        await using var second = new AuthHostFactory(database);
        var restarted = new Browser(second.CreateRawClient());
        restarted.SetCookie(Browser.SessionCookie, session);
        using var me = await restarted.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("agent@example.test", (await JsonAsync(me))["email"]!.GetValue<string>());
    }

    // --- helpers --------------------------------------------------------------------------------------------------

    private static string Hash(string password) => new PasswordHasher<object>().HashPassword(new object(), password);

    private static async Task<JsonNode> JsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;

    /// <summary>Status, headers and body, without the per-request trace and correlation IDs.</summary>
    private static async Task<string> FingerprintAsync(HttpResponseMessage response)
    {
        var body = (await JsonAsync(response)).AsObject();
        body.Remove("traceId");
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(h => !h.Key.Equals("X-Correlation-Id", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            .Select(h => $"{h.Key}: {string.Join(",", h.Value)}")
            .Order(StringComparer.Ordinal);
        return $"{(int)response.StatusCode}\n{string.Join("\n", headers)}\n{body.ToJsonString()}";
    }

    private static void AssertSessionCookieCleared(HttpResponseMessage response)
    {
        var cookie = Assert.Single(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        Assert.Equal(string.Empty, cookie.Value.ToString());
        Assert.True(cookie.Expires < TimeProvider.System.GetUtcNow());
    }

    private static void AssertPasswordNotLogged(AuthHostFactory host, string password)
    {
        Assert.NotEmpty(host.Logs.Entries);
        Assert.All(host.Logs.Entries, e =>
        {
            Assert.DoesNotContain(password, e.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(password, e.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
            Assert.All(e.Scope.Values, v => Assert.DoesNotContain(password, v?.ToString() ?? string.Empty, StringComparison.Ordinal));
        });
    }

    /// <summary>"EventType Actor Target Ip" per audit row, oldest first; "-" for null.</summary>
    private Task<List<string>> AuditAsync() =>
        database.ColumnAsync("""
            SELECT EventType + ' ' + COALESCE(LOWER(CAST(ActorUserId AS varchar(36))), '-') + ' '
                + COALESCE(LOWER(CAST(TargetUserId AS varchar(36))), '-') + ' ' + COALESCE(IpAddress, '-')
            FROM [identity].AuthAuditLog ORDER BY Id
            """);

    private Task<int> InsertTeamAsync(string name, bool isActive = true) =>
        database.ScalarAsync<int>(
            "INSERT INTO directory.Teams (Name, IsActive, CreatedAt) OUTPUT INSERTED.Id VALUES (@name, @active, SYSUTCDATETIME())",
            ("@name", name),
            ("@active", isActive));

    private Task<int> InsertMembershipAsync(int teamId, Guid userId, bool isLead) =>
        database.ExecuteAsync(
            "INSERT INTO directory.TeamMemberships (TeamId, UserId, IsLead, AddedAt) VALUES (@team, @user, @lead, SYSUTCDATETIME())",
            ("@team", teamId),
            ("@user", userId),
            ("@lead", isLead));
}
