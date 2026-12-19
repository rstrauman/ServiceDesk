using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Outbox;
using ServiceDesk.SharedKernel.Ids;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// D-052 (B-012 AC 5, 9): server-side sessions in <c>identity.Sessions</c>, through HTTP on the real Program, and the
/// sign-out audit event.
/// </summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed class SessionStoreTests(IdentityDatabase database) : IAsyncLifetime
{
    private const string _password = "Correct-Horse-Battery-12";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task D052_a_replayed_cookie_after_logout_is_401_and_the_logout_is_audited()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");
        var copied = browser.Session!;
        Assert.Equal(1, await SessionCountAsync(id));

        using (var logout = await browser.PostAsync("/api/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        Assert.Equal(0, await SessionCountAsync(id));
        var replay = new Browser(host.CreateRawClient());
        replay.SetCookie(Browser.SessionCookie, copied);
        using var me = await replay.GetAsync("/api/auth/me");

        await ProblemAssert.IsProblemAsync(me, HttpStatusCode.Unauthorized, "unauthenticated");
        Assert.Equal(
            [$"LoginSucceeded {id} {id} 203.0.113.7", $"Logout {id} {id} 203.0.113.7"],
            await database.ColumnAsync("""
                SELECT EventType + ' ' + LOWER(CAST(ActorUserId AS varchar(36))) + ' ' + LOWER(CAST(TargetUserId AS varchar(36))) + ' ' + IpAddress
                FROM [identity].AuthAuditLog ORDER BY Id
                """));
    }

    [Fact]
    public async Task D052_a_logout_without_a_session_is_401_and_not_audited()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var signedIn = await SignedInAsync(host, "agent@example.test");
        var copied = signedIn.Session!;
        using (var logout = await signedIn.PostAsync("/api/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        // The ended session's cookie, and no cookie at all.
        var replay = await new Browser(host.CreateRawClient()).StartAsync();
        replay.SetCookie(Browser.SessionCookie, copied);
        using var withOldCookie = await replay.PostAsync("/api/auth/logout");
        await ProblemAssert.IsProblemAsync(withOldCookie, HttpStatusCode.Unauthorized, "unauthenticated");
        var anonymous = await new Browser(host.CreateRawClient()).StartAsync();
        using var withoutCookie = await anonymous.PostAsync("/api/auth/logout");
        await ProblemAssert.IsProblemAsync(withoutCookie, HttpStatusCode.Unauthorized, "unauthenticated");

        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE EventType = 'Logout' AND TargetUserId = @id", ("@id", id)));
    }

    [Fact]
    public async Task D052_logging_out_one_session_leaves_the_other_working()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var laptop = await SignedInAsync(host, "agent@example.test");
        var phone = await SignedInAsync(host, "agent@example.test");
        var laptopCookie = laptop.Session!;
        Assert.NotEqual(laptopCookie, phone.Session);
        Assert.Equal(2, await SessionCountAsync(id));

        using (var logout = await laptop.PostAsync("/api/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        Assert.Equal(1, await SessionCountAsync(id));
        laptop.SetCookie(Browser.SessionCookie, laptopCookie);
        using (var ended = await laptop.GetAsync("/api/auth/me"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        }

        using var stillIn = await phone.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, stillIn.StatusCode);
    }

    [Fact]
    public async Task D052_EndAllAsync_ends_every_session_of_the_user_or_all_but_the_kept_one()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var otherId = await database.InsertUserAsync("other@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var first = await SignedInAsync(host, "agent@example.test");
        var second = await SignedInAsync(host, "agent@example.test");
        var before = await SessionIdsAsync(id);
        var current = await SignedInAsync(host, "agent@example.test");
        var currentId = Assert.Single((await SessionIdsAsync(id)).Except(before));
        var other = await SignedInAsync(host, "other@example.test");

        // Keeps the caller's own session, e.g. after a password change on this device.
        var keep = new ClaimsPrincipal(new ClaimsIdentity([new Claim("servicedesk:sid", currentId)], "Test"));
        Assert.Equal(2, await IdentityInternals.EndAllAsync(host.Services, id, keep));

        Assert.Equal([currentId], await SessionIdsAsync(id));
        await AssertStatusAsync(first, HttpStatusCode.Unauthorized);
        await AssertStatusAsync(second, HttpStatusCode.Unauthorized);
        await AssertStatusAsync(current, HttpStatusCode.OK);

        // Without one to keep, every session ends (e.g. deactivation). Other users are untouched.
        Assert.Equal(1, await IdentityInternals.EndAllAsync(host.Services, id, keep: null));

        Assert.Equal(0, await SessionCountAsync(id));
        await AssertStatusAsync(current, HttpStatusCode.Unauthorized);
        await AssertStatusAsync(other, HttpStatusCode.OK);
        Assert.Equal(1, await SessionCountAsync(otherId));
    }

    [Fact]
    public async Task D052_the_signed_in_principal_carries_its_session_id_for_EndAllAsync()
    {
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        await using var probe = host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddTransient<IStartupFilter, SessionIdProbe>()));
        var browser = await new Browser(probe.CreateClient(new() { BaseAddress = AuthHostFactory.BaseAddress, HandleCookies = false })).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var response = await browser.GetAsync(SessionIdProbe.Path);
        var claimed = await response.Content.ReadAsStringAsync(Ct);

        // The hash in the table, never the cookie's key.
        Assert.Equal(Assert.Single(await SessionIdsAsync(id)), claimed);
    }

    [Fact]
    public async Task D052_deactivation_and_a_changed_stamp_delete_the_session_row_at_revalidation()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        var deactivated = await database.InsertUserAsync("gone@example.test", passwordHash: Hash(_password));
        var restamped = await database.InsertUserAsync("stamp@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var gone = await SignedInAsync(host, "gone@example.test");
        var stamp = await SignedInAsync(host, "stamp@example.test");

        await database.ExecuteAsync("UPDATE [identity].Users SET IsActive = 0 WHERE Id = @id", ("@id", deactivated));
        await database.ExecuteAsync("UPDATE [identity].Users SET SecurityStamp = NEWID() WHERE Id = @id", ("@id", restamped));
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        await AssertStatusAsync(gone, HttpStatusCode.Unauthorized);
        await AssertStatusAsync(stamp, HttpStatusCode.Unauthorized);
        Assert.Equal(0, await SessionCountAsync(deactivated));
        Assert.Equal(0, await SessionCountAsync(restamped));
    }

    [Fact]
    public async Task D052_expiry_slides_with_writes_at_most_once_a_minute_and_an_expired_row_is_401()
    {
        var now = TimeProvider.System.GetUtcNow();
        var start = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)); // Whole seconds: datetime2(3) keeps them exactly.
        var clock = new ManualTimeProvider(start);
        var id = await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var remembered = await database.InsertUserAsync("remembered@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await SignedInAsync(host, "agent@example.test");
        var t0 = start.UtcDateTime;
        Assert.Equal((t0, t0, t0.AddHours(8)), await TimesAsync(id));

        // Remember me: 14 days, matching the cookie.
        _ = await SignedInAsync(host, "remembered@example.test", rememberMe: true);
        Assert.Equal(t0.AddDays(14), (await TimesAsync(remembered)).ExpiresAt);

        // Within a minute of the last write: no write.
        clock.Advance(TimeSpan.FromSeconds(30));
        await AssertStatusAsync(browser, HttpStatusCode.OK);
        Assert.Equal((t0, t0, t0.AddHours(8)), await TimesAsync(id));

        // A minute on: LastSeenAt and the sliding ExpiresAt move forward.
        clock.Advance(TimeSpan.FromSeconds(31));
        await AssertStatusAsync(browser, HttpStatusCode.OK);
        var t1 = t0.AddSeconds(61);
        Assert.Equal((t0, t1, t1.AddHours(8)), await TimesAsync(id));

        // And again only after another minute.
        clock.Advance(TimeSpan.FromSeconds(59));
        await AssertStatusAsync(browser, HttpStatusCode.OK);
        Assert.Equal((t0, t1, t1.AddHours(8)), await TimesAsync(id));

        // An expired row is no session, whatever the cookie says.
        await database.ExecuteAsync("UPDATE [identity].Sessions SET ExpiresAt = @at WHERE UserId = @id", ("@at", t1), ("@id", id));
        await AssertStatusAsync(browser, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task D052_the_table_holds_only_the_key_hash_and_an_encrypted_ticket()
    {
        var id = await database.InsertUserAsync("agent@example.test", displayName: "Agnes Agent", passwordHash: Hash(_password));
        await database.InsertRoleAsync("Agent");
        await database.AddToRoleAsync(id, "Agent");
        await using var host = new AuthHostFactory(database);
        var browser = await SignedInAsync(host, "agent@example.test");

        await using var connection = await database.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Ticket FROM [identity].Sessions";
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        var sessionId = (byte[])reader[0];
        var ticket = (byte[])reader[1];

        Assert.Equal(32, sessionId.Length);
        Assert.NotEqual(Encoding.ASCII.GetBytes(browser.Session!).Take(32), sessionId);
        foreach (var secret in new[] { "agent@example.test", "AGENT@EXAMPLE.TEST", "Agnes Agent", id.ToString(), "Agent", "nameidentifier" })
        {
            Assert.False(Contains(ticket, Encoding.UTF8.GetBytes(secret)), $"The stored ticket contains '{secret}' in UTF-8.");
            Assert.False(Contains(ticket, Encoding.Unicode.GetBytes(secret)), $"The stored ticket contains '{secret}' in UTF-16.");
        }
    }

    [Fact]
    public async Task D052_cleanup_deletes_only_expired_sessions()
    {
        var expiredUser = await database.InsertUserAsync("expired@example.test", passwordHash: Hash(_password));
        var liveUser = await database.InsertUserAsync("live@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        _ = await SignedInAsync(host, "expired@example.test");
        var live = await SignedInAsync(host, "live@example.test");
        await database.ExecuteAsync("UPDATE [identity].Sessions SET ExpiresAt = DATEADD(second, -1, SYSUTCDATETIME()) WHERE UserId = @id", ("@id", expiredUser));

        Assert.Equal(1, await IdentityInternals.RunSessionCleanupAsync(host.Services));

        Assert.Equal(0, await SessionCountAsync(expiredUser));
        Assert.Equal(1, await SessionCountAsync(liveUser));
        await AssertStatusAsync(live, HttpStatusCode.OK);
        Assert.Equal(0, await IdentityInternals.RunSessionCleanupAsync(host.Services));
    }

    [Fact]
    public async Task D052_the_cleanup_job_runs_at_startup_when_enabled()
    {
        var user = await database.InsertUserAsync("agent@example.test");
        await InsertSessionAsync(user, expiresAt: "DATEADD(minute, -1, SYSUTCDATETIME())");
        await InsertSessionAsync(user, expiresAt: "DATEADD(hour, 1, SYSUTCDATETIME())");

        await using var host = new AuthHostFactory(database, new() { ["Identity:SessionCleanupEnabled"] = "true" });
        using var client = host.CreateRawClient();

        var deadline = TimeProvider.System.GetUtcNow().AddSeconds(15);
        while (await SessionCountAsync(user) != 1 && TimeProvider.System.GetUtcNow() < deadline)
        {
            await Task.Delay(100, Ct);
        }

        Assert.Equal(1, await SessionCountAsync(user));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Sessions WHERE ExpiresAt <= SYSUTCDATETIME()"));
    }

    // --- helpers --------------------------------------------------------------------------------------------------

    private static string Hash(string password) => new PasswordHasher<object>().HashPassword(new object(), password);

    private static async Task<Browser> SignedInAsync(AuthHostFactory host, string email, bool rememberMe = false)
    {
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using var login = await browser.LoginAsync(email, _password, rememberMe);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.NotNull(browser.Session);
        return browser;
    }

    private static async Task AssertStatusAsync(Browser browser, HttpStatusCode expected)
    {
        using var response = await browser.GetAsync("/api/auth/me");
        Assert.Equal(expected, response.StatusCode);
    }

    private static bool Contains(byte[] haystack, byte[] needle) =>
        haystack.AsSpan().IndexOf(needle) >= 0;

    private Task<int> SessionCountAsync(Guid userId) =>
        database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Sessions WHERE UserId = @id", ("@id", userId));

    /// <summary>The user's session IDs as lower-case hex, the form of the session ID claim.</summary>
    private Task<List<string>> SessionIdsAsync(Guid userId) =>
        database.ColumnAsync("SELECT LOWER(CONVERT(varchar(64), Id, 2)) FROM [identity].Sessions WHERE UserId = @id ORDER BY CreatedAt", ("@id", userId));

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

    private Task<int> InsertSessionAsync(Guid userId, string expiresAt) =>
#pragma warning disable CA2100 // expiresAt is a constant SQL expression from the test.
        database.ExecuteAsync(
            $"""
            INSERT INTO [identity].Sessions (Id, UserId, Ticket, CreatedAt, LastSeenAt, ExpiresAt)
            VALUES (CRYPT_GEN_RANDOM(32), @user, 0x00, SYSUTCDATETIME(), SYSUTCDATETIME(), {expiresAt})
            """,
            ("@user", userId));
#pragma warning restore CA2100
}

/// <summary>Returns the session ID claim of the request's authenticated principal.</summary>
internal sealed class SessionIdProbe : IStartupFilter
{
    public const string Path = "/test-session-id";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Map(Path, branch => branch.Run(async context =>
        {
            var result = await context.AuthenticateAsync();
            await context.Response.WriteAsync(result.Principal?.FindFirst("servicedesk:sid")?.Value ?? "none");
        }));
        next(app);
    };
}

/// <summary>Reaches Identity's internal session services by name: integration tests see only Contracts (D-021).</summary>
internal static class IdentityInternals
{
    private static readonly Assembly _identity = typeof(ServiceDesk.Identity.IdentityModule).Assembly;

    public static async Task<int> EndAllAsync(IServiceProvider services, Guid userId, ClaimsPrincipal? keep)
    {
        var type = _identity.GetType("ServiceDesk.Identity.Application.IUserSessions", throwOnError: true)!;
        await using var scope = services.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService(type);
        return await (Task<int>)type.GetMethod("EndAllAsync")!.Invoke(sessions, [new UserId(userId), keep, CancellationToken.None])!;
    }

    /// <summary>The cookie's session store, through the framework's public interface.</summary>
    public static ITicketStore TicketStore(IServiceProvider services) =>
        (ITicketStore)services.GetRequiredService(
            _identity.GetType("ServiceDesk.Identity.Infrastructure.Sessions.SessionTicketStore", throwOnError: true)!);

    public static async Task<int> RunSessionCleanupAsync(IServiceProvider services)
    {
        var type = _identity.GetType("ServiceDesk.Identity.Application.SessionCleanupJob", throwOnError: true)!;
        var job = services.GetRequiredService(type);
        var run = type.GetMethod("RunOnceAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return await (Task<int>)run.Invoke(job, [CancellationToken.None])!;
    }
}
