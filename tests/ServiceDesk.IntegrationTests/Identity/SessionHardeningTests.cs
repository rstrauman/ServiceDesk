using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Outbox;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// B-012 security review: a sign-in always starts a new session (session fixation), failures cost the same database
/// work, sessions end 30 days after sign-in (D-053), and the request's principal always knows its session.
/// </summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class SessionHardeningTests(IdentityDatabase database) : IAsyncLifetime
{
    private const string _password = "Correct-Horse-Battery-12";
    private const string _sessionKeyClaim = "Microsoft.AspNetCore.Authentication.Cookies-SessionId";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // --- B1: session fixation --------------------------------------------------------------------------------------

    [Fact]
    public async Task B012_signing_in_as_B_over_As_session_starts_a_new_session_and_ends_As()
    {
        var a = await database.InsertUserAsync("a@example.test", passwordHash: Hash(_password));
        var b = await database.InsertUserAsync("b@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "a@example.test");
        var aCookie = browser.Session!;
        var aKey = SessionKey(host, aCookie);

        // The SPA's XSRF token is A's: it still validates on the sign-in request.
        using (var login = await browser.LoginAsync("b@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        Assert.NotEqual(aCookie, browser.Session);
        Assert.NotEqual(aKey, SessionKey(host, browser.Session!));
        Assert.Equal(0, await SessionCountAsync(a));
        Assert.Equal(1, await SessionCountAsync(b));
        Assert.Equal("b@example.test", await MeEmailAsync(browser));

        // Whoever kept A's cookie holds nothing: not A's session, and not B's.
        var holder = new Browser(host.CreateRawClient());
        holder.SetCookie(Browser.SessionCookie, aCookie);
        using var replay = await holder.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(replay, HttpStatusCode.Unauthorized, "unauthenticated");

        // The reissued XSRF token is B's.
        using var logout = await browser.PostAsync("/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task B012_a_planted_session_cookie_never_becomes_the_victims_session()
    {
        _ = await database.InsertUserAsync("attacker@example.test", passwordHash: Hash(_password));
        var victim = await database.InsertUserAsync("victim@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var attacker = await SignedInAsync(host, "attacker@example.test");
        var planted = attacker.Session!;

        // The victim's browser has its own anonymous XSRF token and the attacker's session cookie.
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        browser.SetCookie(Browser.SessionCookie, planted);

        // The token doesn't match the planted session's user: rejected with a fresh token, as for any stale token,
        // and the SPA retries once (antiforgeryRetryInterceptor).
        using (var first = await browser.LoginAsync("victim@example.test", _password))
        {
            await ProblemAssert.IsProblemAsync(first, HttpStatusCode.BadRequest, "antiforgery-failed");
        }

        using (var retry = await browser.LoginAsync("victim@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        }

        Assert.NotEqual(planted, browser.Session);
        Assert.NotEqual(SessionKey(host, planted), SessionKey(host, browser.Session!));
        Assert.Equal(1, await SessionCountAsync(victim));
        Assert.Equal("victim@example.test", await MeEmailAsync(browser));
        using var stolen = await attacker.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, stolen.StatusCode);
    }

    [Fact]
    public async Task B012_signing_in_again_as_the_same_user_gets_a_new_key_and_ends_the_old_session()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");
        var oldCookie = browser.Session!;
        var oldIds = await SessionIdsAsync(id);

        using (var again = await browser.LoginAsync("agent@example.test", _password, rememberMe: true))
        {
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        }

        Assert.NotEqual(SessionKey(host, oldCookie), SessionKey(host, browser.Session!));
        var newIds = await SessionIdsAsync(id);
        Assert.Single(newIds);
        Assert.Empty(newIds.Intersect(oldIds));
        Assert.Equal("agent@example.test", await MeEmailAsync(browser));

        var holder = new Browser(host.CreateRawClient());
        holder.SetCookie(Browser.SessionCookie, oldCookie);
        using var replay = await holder.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Theory]
    [InlineData("__host-sd-session")]
    [InlineData("__HOST-SD-SESSION")]
    public async Task B012_a_session_cookie_sent_in_another_case_is_set_aside_too(string cookieName)
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");
        var oldCookie = browser.Session!;
        var oldIds = await SessionIdsAsync(id);

        // The framework reads cookie names without regard to case: the variant is the session for the cookie handler.
        var variant = new Browser(host.CreateRawClient());
        foreach (var (name, value) in browser.Cookies.Where(c => c.Key != Browser.SessionCookie))
        {
            variant.SetCookie(name, value);
        }

        variant.SetCookie(cookieName, oldCookie);
        using (var login = await variant.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        Assert.NotEqual(SessionKey(host, oldCookie), SessionKey(host, variant.Session!));
        var newIds = await SessionIdsAsync(id);
        Assert.Single(newIds);
        Assert.Empty(newIds.Intersect(oldIds));
    }

    [Fact]
    public async Task B012_a_failed_sign_in_over_a_live_session_ends_it_clears_the_cookie_and_the_next_try_works()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");
        var oldCookie = browser.Session!;

        using (var failed = await browser.LoginAsync("agent@example.test", "Wrong-Horse-Battery-123"))
        {
            await ProblemAssert.IsProblemAsync(failed, HttpStatusCode.Unauthorized, "invalid-credentials");
            var cleared = Assert.Single(Browser.SetCookies(failed), c => c.Name == Browser.SessionCookie);
            Assert.True(cleared.Expires < TimeProvider.System.GetUtcNow());
            Assert.Contains(Browser.SetCookies(failed), c => c.Name == XsrfTokens.RequestCookieName);
        }

        Assert.Null(browser.Session);
        Assert.Equal(0, await SessionCountAsync(id));
        var holder = new Browser(host.CreateRawClient());
        holder.SetCookie(Browser.SessionCookie, oldCookie);
        using (var replay = await holder.GetAsync("/api/auth/me"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        }

        // The reissued XSRF token is an anonymous one: the next attempt needs no antiforgery retry.
        using var next = await browser.LoginAsync("agent@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
    }

    [Fact]
    public async Task B012_a_sign_in_rejected_by_antiforgery_leaves_the_session_alone()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");

        using (var forged = await browser.SendAsync(HttpMethod.Post, "/api/auth/login", new { email = "agent@example.test", password = _password }, xsrf: null))
        {
            await ProblemAssert.IsProblemAsync(forged, HttpStatusCode.BadRequest, "antiforgery-failed");
        }

        Assert.Equal(1, await SessionCountAsync(id));
        Assert.Equal("agent@example.test", await MeEmailAsync(browser));
    }

    [Fact]
    public async Task B012_a_renewal_with_another_users_ticket_changes_nothing_and_a_row_holding_one_is_no_session()
    {
        var a = await database.InsertUserAsync("a@example.test", passwordHash: Hash(_password));
        var b = await database.InsertUserAsync("b@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "a@example.test");
        var key = SessionKey(host, browser.Session!);
        var store = IdentityInternals.TicketStore(host.Services);
        var before = await RowAsync(a);

        var bTicket = new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, b.ToString())], IdentityConstants.ApplicationScheme)),
            new AuthenticationProperties { ExpiresUtc = TimeProvider.System.GetUtcNow().AddDays(1) },
            IdentityConstants.ApplicationScheme);
        await store.RenewAsync(key, bTicket, new DefaultHttpContext(), Ct);

        Assert.Equal(before, await RowAsync(a));
        Assert.Equal("a@example.test", await MeEmailAsync(browser));

        // Control: the same renewal with A's own ticket does write.
        var aTicket = Assert.IsType<AuthenticationTicket>(await store.RetrieveAsync(key, new DefaultHttpContext(), Ct));
        aTicket.Properties.ExpiresUtc = TimeProvider.System.GetUtcNow().AddDays(1);
        await store.RenewAsync(key, aTicket, new DefaultHttpContext(), Ct);
        Assert.NotEqual(before, await RowAsync(a));

        // A row whose ticket is not its user's is refused.
        await database.ExecuteAsync("UPDATE [identity].Sessions SET UserId = @b WHERE UserId = @a", ("@b", b), ("@a", a));
        using var me = await browser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    // --- S1 / S-A: every failure costs the same database work, and never a 500 ------------------------------------

    [Fact]
    public async Task B012_every_failure_costs_the_same_database_round_trips()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await database.InsertUserAsync("unconfirmed@example.test", passwordHash: Hash(_password), emailConfirmed: false);
        var locked = await database.InsertUserAsync("locked@example.test", passwordHash: Hash(_password));
        await database.ExecuteAsync("UPDATE [identity].Users SET LockoutEnd = DATEADD(minute, 10, SYSDATETIMEOFFSET()) WHERE Id = @id", ("@id", locked));
        var log = new DbCommandLog();
        await using var host = new AuthHostFactory(database, commands: log);

        var unknown = await FailedLoginCommandsAsync(host, log, "nobody@example.test", _password);
        var wrongPassword = await FailedLoginCommandsAsync(host, log, "agent@example.test", "Wrong-Horse-Battery-123");
        var lockedOut = await FailedLoginCommandsAsync(host, log, "locked@example.test", _password);
        var unconfirmed = await FailedLoginCommandsAsync(host, log, "unconfirmed@example.test", _password);

        // One lookup, then one transaction: the atomic failure-count UPDATE (matching no row when there is nothing to
        // count) and the audit INSERT. No extra SELECT for user validation, no retry.
        Assert.Equal(["SELECT", "BEGIN TRANSACTION", "UPDATE", "INSERT", "COMMIT"], unknown);
        Assert.Equal(unknown, wrongPassword);
        Assert.Equal(unknown, lockedOut);
        Assert.Equal(unknown, unconfirmed);
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Email = 'agent@example.test'"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Email = 'unconfirmed@example.test'"));
    }

    [Fact]
    public async Task B012_a_failure_that_races_other_attempts_on_every_write_is_still_a_401_counted_once_and_audited_once()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var log = new DbCommandLog();
        await using var host = new AuthHostFactory(database, commands: log);

        // Before each of this request's writes, another attempt on the same account saves first (new stamp, count + 1).
        log.BeforeEachUpdate(() => database.ExecuteAsync(
            "UPDATE [identity].Users SET AccessFailedCount = AccessFailedCount + 1, ConcurrencyStamp = NEWID() WHERE Id = @id", ("@id", id)));
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var browser = await new Browser(host.CreateRawClient()).StartAsync();
            using var response = await browser.LoginAsync("agent@example.test", "Wrong-Horse-Battery-123");
            await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        // Two simulated attempts and two real ones, each counted once.
        Assert.Equal(4, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Id = @id", ("@id", id)));
        Assert.Equal(2, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE TargetUserId = @id", ("@id", id)));
    }

    [Fact]
    public async Task B012_a_successful_sign_in_that_races_another_attempt_still_succeeds()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var log = new DbCommandLog();
        await using var host = new AuthHostFactory(database, commands: log);
        log.BeforeEachUpdate(() => database.ExecuteAsync(
            "UPDATE [identity].Users SET AccessFailedCount = AccessFailedCount + 1, ConcurrencyStamp = NEWID() WHERE Id = @id", ("@id", id)));
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.LoginAsync("agent@example.test", _password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Id = @id", ("@id", id)));
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users WHERE Id = @id AND LastLoginAt IS NOT NULL", ("@id", id)));
    }

    [Fact]
    public async Task B012_a_parallel_burst_of_wrong_passwords_is_all_401s_and_locks_the_account_exactly_once()
    {
        const int burst = 12;
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browsers = await Task.WhenAll(Enumerable.Range(0, burst).Select(_ => new Browser(host.CreateRawClient()).StartAsync()));

        var responses = await Task.WhenAll(browsers.Select(b => b.LoginAsync("agent@example.test", "Wrong-Horse-Battery-123")));

        foreach (var response in responses)
        {
            using (response)
            {
                await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
            }
        }

        // The fifth counted failure locks; the UPDATE counts nothing while locked, so the count restarts at 0 and stays.
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Id = @id", ("@id", id)));
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users WHERE Id = @id AND LockoutEnd > SYSDATETIMEOFFSET()", ("@id", id)));
        Assert.Equal(
            ["LockedOut 1", $"LoginFailed {burst}"],
            await database.ColumnAsync("SELECT EventType + ' ' + CAST(COUNT(*) AS varchar(9)) FROM [identity].AuthAuditLog WHERE TargetUserId = @id GROUP BY EventType ORDER BY EventType", ("@id", id)));
    }

    // --- S2 (D-053): the absolute lifetime -------------------------------------------------------------------------

    [Fact]
    public async Task D053_a_remember_me_session_used_every_day_ends_30_days_after_sign_in()
    {
        var now = TimeProvider.System.GetUtcNow();
        var start = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var clock = new ManualTimeProvider(start);
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await SignedInAsync(host, "agent@example.test", rememberMe: true);
        var limit = start.AddDays(30);

        for (var day = 1; day <= 29; day++)
        {
            clock.Advance(TimeSpan.FromDays(1));
            using var me = await browser.GetAsync("/api/auth/me");
            Assert.True(me.StatusCode == HttpStatusCode.OK, $"Day {day}: {me.StatusCode}");

            // Renewed (revalidation), sliding 14 days, but never past the limit: the cookie and the row.
            var cookie = Assert.Single(Browser.SetCookies(me), c => c.Name == Browser.SessionCookie);
            var expected = Min(clock.GetUtcNow().AddDays(14), limit);
            Assert.Equal(expected, cookie.Expires);
            Assert.Equal(expected.UtcDateTime, (await TimesAsync(id)).ExpiresAt);
        }

        clock.Advance(TimeSpan.FromDays(1));
        using var ended = await browser.GetAsync("/api/auth/me");
        await ProblemAssert.IsProblemAsync(ended, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Equal(0, await SessionCountAsync(id));
    }

    // --- N2: the principal knows its session -----------------------------------------------------------------------

    [Fact]
    public async Task B012_the_principal_set_at_sign_in_carries_its_session_id()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var recorder = new SignInPrincipalRecorder();
        await using var host = new AuthHostFactory(database);
        await using var recorded = host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter>(recorder)));
        var browser = await new Browser(recorded.CreateClient(new() { BaseAddress = AuthHostFactory.BaseAddress, HandleCookies = false })).StartAsync();

        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        Assert.Equal(Assert.Single(await SessionIdsAsync(id)), recorder.SessionId);
    }

    [Fact]
    public async Task B012_after_revalidation_EndAllAsync_keeping_the_requests_principal_keeps_its_session()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        await using var probe = host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddTransient<IStartupFilter, EndOtherSessionsProbe>()));
        var laptop = await SignedInAsync(probe, "agent@example.test");
        var laptopIds = await SessionIdsAsync(id);
        var phone = await SignedInAsync(probe, "agent@example.test");
        var phoneId = Assert.Single((await SessionIdsAsync(id)).Except(laptopIds));

        // Past the revalidation interval, the principal is rebuilt from the database.
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using (var ended = await phone.GetAsync($"{EndOtherSessionsProbe.Path}?user={id}"))
        {
            Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
            Assert.Equal($"1 {phoneId}", await ended.Content.ReadAsStringAsync(Ct));
        }

        Assert.Equal([phoneId], await SessionIdsAsync(id));
        Assert.Equal("agent@example.test", await MeEmailAsync(phone));
        using var laptopMe = await laptop.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, laptopMe.StatusCode);
    }

    // --- helpers --------------------------------------------------------------------------------------------------

    private static string Hash(string password) => new PasswordHasher<object>().HashPassword(new object(), password);

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static async Task<Browser> SignedInAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, string email, bool rememberMe = false)
    {
        var client = host.CreateClient(new() { BaseAddress = AuthHostFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });
        var browser = await new Browser(client).StartAsync();
        using var login = await browser.LoginAsync(email, _password, rememberMe);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.NotNull(browser.Session);
        return browser;
    }

    private static async Task<List<string>> FailedLoginCommandsAsync(AuthHostFactory host, DbCommandLog log, string email, string password)
    {
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        log.Clear();
        using var response = await browser.LoginAsync(email, password);
        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        return [.. log.Entries];
    }

    /// <summary>The random key inside a session cookie (the cookie itself is the encrypted key).</summary>
    private static string SessionKey(AuthHostFactory host, string cookie)
    {
        var options = host.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var ticket = Assert.IsType<AuthenticationTicket>(options.TicketDataFormat.Unprotect(cookie));
        return Assert.Single(ticket.Principal.FindAll(_sessionKeyClaim)).Value;
    }

    private static async Task<string?> MeEmailAsync(Browser browser)
    {
        using var me = await browser.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(await me.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("email").GetString();
    }

    private Task<int> SessionCountAsync(Guid userId) =>
        database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Sessions WHERE UserId = @id", ("@id", userId));

    private Task<List<string>> SessionIdsAsync(Guid userId) =>
        database.ColumnAsync("SELECT LOWER(CONVERT(varchar(64), Id, 2)) FROM [identity].Sessions WHERE UserId = @id ORDER BY CreatedAt", ("@id", userId));

    private async Task<string> RowAsync(Guid userId) =>
        Assert.Single(await database.ColumnAsync(
            """
            SELECT CONVERT(varchar(max), Ticket, 2) + ' ' + CONVERT(varchar(30), LastSeenAt, 126) + ' ' + CONVERT(varchar(30), ExpiresAt, 126)
            FROM [identity].Sessions WHERE UserId = @id
            """,
            ("@id", userId)));

    private async Task<(DateTime CreatedAt, DateTime LastSeenAt, DateTime ExpiresAt)> TimesAsync(Guid userId)
    {
        await using var connection = await database.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CreatedAt, LastSeenAt, ExpiresAt FROM [identity].Sessions WHERE UserId = @id";
        command.Parameters.AddWithValue("@id", userId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetDateTime(0), reader.GetDateTime(1), reader.GetDateTime(2));
    }
}

/// <summary>Records the session ID claim of the request's user as the sign-in request leaves the pipeline.</summary>
internal sealed class SignInPrincipalRecorder : IStartupFilter
{
    public string? SessionId { get; private set; }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, nextMiddleware) =>
        {
            await nextMiddleware(context);
            if (context.Request.Path == "/api/auth/login" && context.Response.StatusCode == StatusCodes.Status200OK)
            {
                SessionId = context.User.FindFirst("servicedesk:sid")?.Value ?? "none";
            }
        });
        next(app);
    };
}

/// <summary>
/// Ends the user's other sessions, keeping the one of the request's authenticated principal, as a password change
/// will. Writes how many ended and the kept session ID.
/// </summary>
internal sealed class EndOtherSessionsProbe : IStartupFilter
{
    public const string Path = "/test-end-other-sessions";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Map(Path, branch => branch.Run(async context =>
        {
            var result = await context.AuthenticateAsync();
            var user = Guid.Parse(context.Request.Query["user"]!);
            var ended = await IdentityInternals.EndAllAsync(context.RequestServices, user, result.Principal);
            await context.Response.WriteAsync($"{ended} {result.Principal?.FindFirst("servicedesk:sid")?.Value ?? "none"}");
        }));
        next(app);
    };
}
