using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.IntegrationTests.Http;
using ServiceDesk.IntegrationTests.Outbox;
using ServiceDesk.Notifications.Contracts;
using ServiceDesk.SharedKernel.Http;

namespace ServiceDesk.IntegrationTests.Identity;

/// <summary>
/// B-014 backend AC 1–8 (API_CONTRACTS §2 <c>register</c>, <c>verify-email</c>, <c>resend-verification</c>;
/// SECURITY §2.1, §2.2, §5; WORKFLOWS §5; D-054: no password at registration, it is set on the emailed link; D-055)
/// through HTTP on the real Program and a migrated test database. Email jobs are off in tests, so every queued email
/// stays in <c>notifications.EmailMessages</c> with its bodies.
/// </summary>
[Collection(IdentityCollectionDefinition.Name)]
public sealed partial class RegistrationEndpointsTests(IdentityDatabase database) : IAsyncLifetime
{
    private const string _password = "Correct-Horse-Battery-12";
    private const string _otherPassword = "Another-Horse-Battery-34";
    private const string _developmentBaseUrl = "http://localhost:4200";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // --- AC 1: register -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task D054_a_new_email_creates_a_passwordless_unconfirmed_active_consumer_requester_and_queues_VerifyEmail()
    {
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        // A password sent anyway is not part of the contract: it is ignored, never hashed, never stored.
        using var response = await browser.PostAsync("/api/auth/register", new { email = "  new@example.test ", displayName = "  Ada Lovelace  ", password = _password });

        await AssertAcceptedAsync(response);
        Assert.DoesNotContain(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        var user = Assert.Single(await database.ColumnAsync(
            """
            SELECT CONCAT(Email, '|', DisplayName, '|', Kind, '|', COALESCE(CAST(OrganizationId AS varchar(10)), '-'), '|',
                EmailConfirmed, '|', IsActive, '|', LockoutEnabled, '|', IIF(PasswordHash IS NULL, 'no-hash', 'hash'), '|',
                IIF(LEN(SecurityStamp) > 0, 'stamp', 'no-stamp'))
            FROM [identity].Users
            """));
        Assert.Equal("new@example.test|Ada Lovelace|Requester|-|0|1|1|no-hash|stamp", user);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].UserRoles"));
        Assert.Empty(calls.Hashed);
        Assert.Empty(calls.Verified);

        var email = Assert.Single(await EmailsAsync());
        Assert.Equal(("VerifyEmail", "new@example.test", true), (email.Template, email.ToAddress, email.ContainsSecret));
        var link = VerificationLink(email);
        Assert.Equal(await UserIdAsync("new@example.test"), link.UserId);
        Assert.StartsWith($"{_developmentBaseUrl}/verify-email?userId={link.UserId}&token=", link.Url, StringComparison.Ordinal);
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog"));
    }

    [Fact]
    public async Task B014_every_register_path_gives_the_same_response_hashes_nothing_and_queues_exactly_one_email()
    {
        var verifiedHash = Hash(_password);
        var verified = await database.InsertUserAsync("verified@example.test", kind: "Requester", displayName: "Verified Name", passwordHash: verifiedHash);
        var unverified = await database.InsertUserAsync("pending@example.test", kind: "Requester", displayName: "Pending Name", emailConfirmed: false);
        var gone = await database.InsertUserAsync("gone@example.test", kind: "Requester", displayName: "Gone Name", emailConfirmed: false, isActive: false);
        var unverifiedStamp = await StampAsync(unverified);
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);

        var fingerprints = new List<string>();
        foreach (var address in new[] { "new@example.test", "verified@example.test", "pending@example.test", "gone@example.test" })
        {
            var browser = await new Browser(host.CreateRawClient()).StartAsync();
            var emailsBefore = (await EmailsAsync()).Count;

            using var response = await RegisterAsync(browser, address, "Typed Name");

            await AssertAcceptedAsync(response);
            fingerprints.Add(Fingerprint(response));
            Assert.Equal(emailsBefore + 1, (await EmailsAsync()).Count);
        }

        Assert.Single(fingerprints.Distinct(StringComparer.Ordinal));
        Assert.Empty(calls.Hashed);
        Assert.Empty(calls.Verified);
        Assert.Equal(
            ["VerifyEmail new@example.test", "AccountAlreadyExists verified@example.test", "VerifyEmail pending@example.test", "AccountAlreadyExists gone@example.test"],
            (await EmailsAsync()).Select(e => $"{e.Template} {e.ToAddress}"));

        // Verified and deactivated accounts are untouched. The unverified one takes the newest display name only: no
        // password, and the same security stamp, so earlier links keep working (D-054).
        Assert.Equal($"{verifiedHash}|Verified Name|1", await UserStateAsync(verified));
        Assert.Equal("|Gone Name|0", await UserStateAsync(gone));
        Assert.Equal("|Typed Name|0", await UserStateAsync(unverified));
        Assert.Equal(unverifiedStamp, await StampAsync(unverified));
    }

    [Fact]
    public async Task B014_an_existing_email_matches_whatever_its_case()
    {
        await database.InsertUserAsync("Verified@Example.test", kind: "Requester");
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await RegisterAsync(browser, "VERIFIED@example.TEST", "Someone");

        await AssertAcceptedAsync(response);
        Assert.Equal(["AccountAlreadyExists Verified@Example.test"], (await EmailsAsync()).Select(e => $"{e.Template} {e.ToAddress}"));
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
    }

    [Fact]
    public async Task D054_registering_again_while_unverified_updates_the_name_and_every_link_stays_valid_until_one_is_used()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var first = await RegisterAndGetLinkAsync(browser, "ada@example.test", "Ada");
        var second = await RegisterAndGetLinkAsync(browser, "ada@example.test", "Ada Byron");

        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        Assert.Equal("Ada Byron", await database.ScalarAsync<string>("SELECT DisplayName FROM [identity].Users"));
        Assert.NotEqual(first.Token, second.Token);

        // The older link still works; using it uses up every link.
        using (var verify = await VerifyAsync(browser, first))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        using (var other = await VerifyAsync(browser, second, _otherPassword))
        {
            await ProblemAssert.IsProblemAsync(other, HttpStatusCode.BadRequest, "invalid-token");
        }

        using var login = await browser.LoginAsync("ada@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("Ada Byron", (await JsonAsync(login))["displayName"]!.GetValue<string>());
    }

    [Fact]
    public async Task D054_once_verified_a_registration_changes_nothing_and_sends_AccountAlreadyExists()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        using (var verify = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        var before = await UserStateAsync(link.UserId);
        var stamp = await StampAsync(link.UserId);
        using (var again = await RegisterAsync(browser, "ada@example.test", "Mallory"))
        {
            await AssertAcceptedAsync(again);
        }

        Assert.Equal(before, await UserStateAsync(link.UserId));
        Assert.Equal(stamp, await StampAsync(link.UserId));
        Assert.Equal("AccountAlreadyExists", (await EmailsAsync())[^1].Template);
        using var login = await browser.LoginAsync("ada@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task B014_a_parallel_burst_registering_one_new_email_never_500s_and_creates_one_account()
    {
        const int burst = 12;
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, new() { ["RateLimiting:auth-email:PermitLimit"] = "1000" }, hasherCalls: calls);
        var responses = await BurstAsync(host, burst, (b, i) => RegisterAsync(b, "burst@example.test", "Burst"));

        try
        {
            foreach (var response in responses)
            {
                await AssertAcceptedAsync(response);
            }
        }
        finally
        {
            DisposeAll(responses);
        }

        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        Assert.Empty(calls.Hashed);
        var emails = await EmailsAsync();
        Assert.Equal(3, emails.Count); // Every request handed over one email; D-055 queued exactly 3 of them.
        Assert.All(emails, e => Assert.Equal(("VerifyEmail", "burst@example.test"), (e.Template, e.ToAddress)));
        Assert.Equal(burst - 3, host.Logs.Entries.Count(e => e.Message.Contains("email was not queued", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task D054_a_parallel_burst_re_registering_an_unverified_email_never_500s_and_never_touches_the_stamp()
    {
        const int burst = 12;
        var id = await database.InsertUserAsync("pending@example.test", kind: "Requester", emailConfirmed: false);
        var stamp = await StampAsync(id);
        await using var host = new AuthHostFactory(database, new() { ["RateLimiting:auth-email:PermitLimit"] = "1000" });
        var responses = await BurstAsync(host, burst, (b, i) => RegisterAsync(b, "pending@example.test", $"Burst {i:D2}"));

        try
        {
            foreach (var response in responses)
            {
                await AssertAcceptedAsync(response);
            }
        }
        finally
        {
            DisposeAll(responses);
        }

        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        Assert.Matches("^Burst [0-9]{2}$", await database.ScalarAsync<string>("SELECT DisplayName FROM [identity].Users"));
        Assert.Equal(stamp, await StampAsync(id));
        Assert.Equal("|0", await database.ScalarAsync<string>("SELECT CONCAT(PasswordHash, '|', EmailConfirmed) FROM [identity].Users"));
        Assert.Equal(3, (await EmailsAsync()).Count);
    }

    // The two ways a concurrent registration can lose, forced deterministically: another request commits the same
    // email right before Identity's uniqueness check (a SELECT), or right before the user INSERT (the unique index).
    [Theory]
    [InlineData("SELECT", 2)]
    [InlineData("INSERT", 1)]
    public async Task B014_losing_a_registration_race_is_treated_as_an_existing_email(string command, int occurrence)
    {
        var commands = new DbCommandLog();
        var seen = 0;
        await using var host = new AuthHostFactory(database, commands: commands);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        // Armed only now, so start-up reads (e.g. the Data Protection key ring) don't count.
        commands.BeforeEachCommand(async description =>
        {
            if (description.StartsWith(command, StringComparison.Ordinal) && Interlocked.Increment(ref seen) == occurrence)
            {
                await database.InsertUserAsync("race@example.test", kind: "Requester", displayName: "Winner", emailConfirmed: false);
            }
        });

        using var response = await RegisterAsync(browser, "race@example.test", "Loser");

        await AssertAcceptedAsync(response);
        Assert.True(seen >= occurrence, $"The {command} hook never ran.");
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        Assert.Equal("Loser", await database.ScalarAsync<string>("SELECT DisplayName FROM [identity].Users")); // Newest name.
        var email = Assert.Single(await EmailsAsync());
        Assert.Equal("VerifyEmail", email.Template);
        using (var verify = await VerifyAsync(browser, VerificationLink(email)))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        using var login = await browser.LoginAsync("race@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("A", true)]
    [InlineData("100", true)]
    [InlineData("101", false)]
    public async Task B014_register_accepts_a_display_name_of_1_to_100_characters_after_trimming(string name, bool accepted)
    {
        var displayName = int.TryParse(name, out var length) ? "  " + new string('n', length) + "  " : name;
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await RegisterAsync(browser, "ada@example.test", displayName);

        if (accepted)
        {
            await AssertAcceptedAsync(response);
            Assert.Equal(displayName.Trim(), await database.ScalarAsync<string>("SELECT DisplayName FROM [identity].Users"));
            return;
        }

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        Assert.Equal(["displayName"], ErrorKeys(problem));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b@example.test")]
    [InlineData("@example.test")]
    [InlineData("ada@")]
    [InlineData("Ada <ada@example.test>")]
    [InlineData("ada lovelace@example.test")]
    [InlineData("josé@example.test")]
    [InlineData("ada@example.test\r\nBcc: eve@example.test")]
    [InlineData("long")]
    public async Task B014_register_rejects_a_malformed_or_overlong_email(string email)
    {
        if (email == "long")
        {
            email = new string('a', 257 - "@example.test".Length) + "@example.test";
        }

        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await RegisterAsync(browser, email, "Ada");

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        Assert.Equal(["email"], ErrorKeys(problem));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
    }

    [Fact]
    public async Task B014_register_accepts_an_email_of_exactly_256_characters()
    {
        var email = new string('a', 256 - "@example.test".Length) + "@example.test";
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await RegisterAsync(browser, email, "Ada");

        await AssertAcceptedAsync(response);
    }

    [Fact]
    public async Task B014_register_with_missing_fields_reports_each_field_in_camelCase()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.PostAsync("/api/auth/register", new { });

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        Assert.Equal(["displayName", "email"], ErrorKeys(problem));
    }

    [Fact]
    public async Task B014_register_needs_the_xsrf_token()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.SendAsync(HttpMethod.Post, "/api/auth/register", new { email = "ada@example.test", displayName = "Ada" });

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].Users"));
        Assert.Empty(await EmailsAsync());
    }

    [Fact]
    public async Task B014_register_with_a_session_works_and_leaves_the_session_as_it_was()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var login = await browser.LoginAsync("agent@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var session = browser.Session;

        using var response = await RegisterAsync(browser, "new@example.test", "New");

        await AssertAcceptedAsync(response);
        Assert.DoesNotContain(Browser.SetCookies(response), c => c.Name == Browser.SessionCookie);
        Assert.Equal(session, browser.Session);
        using var me = await browser.GetAsync("/api/auth/me");
        Assert.Equal("agent@example.test", (await JsonAsync(me))["email"]!.GetValue<string>());
    }

    // --- AC 2, 3: verify-email sets the password -------------------------------------------------------------------

    [Fact]
    public async Task D054_the_link_sets_the_password_confirms_the_email_and_signs_no_one_in()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        var stamp = await StampAsync(link.UserId);

        using (var before = await browser.LoginAsync("ada@example.test", _password))
        {
            await ProblemAssert.IsProblemAsync(before, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        using (var verify = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
            Assert.Empty(await verify.Content.ReadAsByteArrayAsync(Ct));
            Assert.DoesNotContain(Browser.SetCookies(verify), c => c.Name == Browser.SessionCookie);
        }

        Assert.True(await database.ScalarAsync<bool>("SELECT EmailConfirmed FROM [identity].Users"));
        Assert.NotEqual(stamp, await StampAsync(link.UserId)); // Rotated: the link is used up.
        using (var me = await browser.GetAsync("/api/auth/me"))
        {
            await ProblemAssert.IsProblemAsync(me, HttpStatusCode.Unauthorized, "unauthenticated");
        }

        using var after = await browser.LoginAsync("ada@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    [Fact]
    public async Task D054_failed_sign_ins_against_the_unfinished_account_do_not_carry_over_into_the_finished_one()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");

        // A stranger builds up failures on the account before its owner sets a password.
        for (var i = 0; i < 4; i++)
        {
            using var failed = await browser.LoginAsync("ada@example.test", "a guessed password");
            await ProblemAssert.IsProblemAsync(failed, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        Assert.Equal(4, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users"));

        using (var verify = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        Assert.Equal(0, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users"));
        Assert.True(await database.ScalarAsync<bool>("SELECT CAST(CASE WHEN LockoutEnd IS NULL THEN 1 ELSE 0 END AS bit) FROM [identity].Users"));

        // The owner's first typo is one failure, not the fifth: they aren't locked out.
        using (var typo = await browser.LoginAsync("ada@example.test", "a typo of the password"))
        {
            await ProblemAssert.IsProblemAsync(typo, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        using var signIn = await browser.LoginAsync("ada@example.test", _password);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
    }

    [Fact]
    public async Task D054_a_link_works_once_the_second_use_is_invalid_token_and_changes_nothing()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        using (var first = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        }

        var state = await UserStateAsync(link.UserId);

        using (var second = await VerifyAsync(browser, link, _otherPassword))
        {
            await ProblemAssert.IsProblemAsync(second, HttpStatusCode.BadRequest, "invalid-token");
        }

        Assert.Equal(state, await UserStateAsync(link.UserId));
        using var login = await browser.LoginAsync("ada@example.test", _otherPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task D054_parallel_uses_of_one_link_give_exactly_one_204_and_never_a_500()
    {
        const int burst = 8;
        await using var host = new AuthHostFactory(database, new() { ["RateLimiting:auth-token:PermitLimit"] = "1000" });
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");

        var responses = await BurstAsync(host, burst, (b, i) => VerifyAsync(b, link, $"Parallel-Password-{i:D2}"));

        string winner;
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
            foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.NoContent))
            {
                await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "invalid-token");
            }

            winner = $"Parallel-Password-{Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.NoContent):D2}";
        }
        finally
        {
            DisposeAll(responses);
        }

        // The stored password is the winner's.
        using var login = await browser.LoginAsync("ada@example.test", winner);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task D054_scenario_an_attacker_registers_the_victims_address_and_the_victim_sets_the_password()
    {
        await using var host = new AuthHostFactory(database);
        var attacker = await new Browser(host.CreateRawClient()).StartAsync();
        var victim = await new Browser(host.CreateRawClient()).StartAsync();

        // The attacker registers the victim's address, twice, and can choose no password at all.
        using (var first = await RegisterAsync(attacker, "victim@example.test", "Attacker"))
        {
            await AssertAcceptedAsync(first);
        }

        using (var second = await attacker.PostAsync("/api/auth/register", new { email = "victim@example.test", displayName = "Attacker 2", password = _otherPassword }))
        {
            await AssertAcceptedAsync(second);
        }

        // The links go to the victim's inbox. The victim uses the older one with their own password.
        var links = (await EmailsAsync()).Select(VerificationLink).ToList();
        Assert.Equal(2, links.Count);
        using (var verify = await VerifyAsync(victim, links[0], _password))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        // The victim's password is the account's; nothing the attacker sent works, and the attacker's later link is dead.
        using (var victimLogin = await victim.LoginAsync("victim@example.test", _password))
        {
            Assert.Equal(HttpStatusCode.OK, victimLogin.StatusCode);
        }

        using (var attackerLogin = await attacker.LoginAsync("victim@example.test", _otherPassword))
        {
            await ProblemAssert.IsProblemAsync(attackerLogin, HttpStatusCode.Unauthorized, "invalid-credentials");
        }

        using var replay = await VerifyAsync(attacker, links[1], _otherPassword);
        await ProblemAssert.IsProblemAsync(replay, HttpStatusCode.BadRequest, "invalid-token");
    }

    [Fact]
    public async Task D054_a_link_works_until_24_hours_after_it_was_sent_then_is_invalid()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        await using var host = new AuthHostFactory(database, time: clock);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var first = await RegisterAndGetLinkAsync(browser, "first@example.test");
        var second = await RegisterAndGetLinkAsync(browser, "second@example.test");

        clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        using (var justInTime = await VerifyAsync(browser, first))
        {
            Assert.Equal(HttpStatusCode.NoContent, justInTime.StatusCode);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        using (var expired = await VerifyAsync(browser, second))
        {
            await ProblemAssert.IsProblemAsync(expired, HttpStatusCode.BadRequest, "invalid-token");
        }

        Assert.Equal("|0", await database.ScalarAsync<string>(
            "SELECT CONCAT(PasswordHash, '|', EmailConfirmed) FROM [identity].Users WHERE Id = @id", ("@id", second.UserId)));

        // An expired link can be resent (D-054), and the new one works.
        using (var resend = await browser.PostAsync("/api/auth/resend-verification", new { email = "second@example.test" }))
        {
            await AssertAcceptedAsync(resend);
        }

        using var verify = await VerifyAsync(browser, VerificationLink((await EmailsAsync())[^1]));
        Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
    }

    [Fact]
    public async Task B014_every_verify_failure_is_the_same_400_invalid_token_hashes_nothing_and_changes_nothing()
    {
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var ada = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        var bob = await RegisterAndGetLinkAsync(browser, "bob@example.test");
        var gone = await RegisterAndGetLinkAsync(browser, "gone@example.test");
        var carol = await RegisterAndGetLinkAsync(browser, "carol@example.test");
        await database.ExecuteAsync("UPDATE [identity].Users SET IsActive = 0 WHERE Id = @id", ("@id", gone.UserId));

        // Carol shares Ada's security stamp, so only the user ID in the token tells them apart.
        await database.ExecuteAsync(
            "UPDATE [identity].Users SET SecurityStamp = (SELECT SecurityStamp FROM [identity].Users WHERE Id = @ada) WHERE Id = @carol",
            ("@ada", ada.UserId),
            ("@carol", carol.UserId));
        var tampered = ada.Token[..^4] + (ada.Token[^4..] == "AAAA" ? "BBBB" : "AAAA");
        var before = await database.ColumnAsync("SELECT CONCAT(Id, '|', PasswordHash, '|', EmailConfirmed, '|', SecurityStamp) FROM [identity].Users ORDER BY Id");

        (string? UserId, string? Token)[] failures =
        [
            (Guid.NewGuid().ToString(), ada.Token), // unknown user
            (bob.UserId.ToString(), ada.Token), // another user's token
            (carol.UserId.ToString(), ada.Token), // another user's token, with the same security stamp
            (ada.UserId.ToString(), tampered),
            (ada.UserId.ToString(), "not a token"),
            (ada.UserId.ToString(), "AAAA"),
            (ada.UserId.ToString(), string.Empty),
            (ada.UserId.ToString(), null),
            (ada.UserId.ToString(), new string('A', 5000)),
            ("not-a-guid", ada.Token),
            (Guid.Empty.ToString(), ada.Token),
            (null, ada.Token),
            (gone.UserId.ToString(), gone.Token), // deactivated account
        ];

        var fingerprints = new List<string>();
        foreach (var (userId, token) in failures)
        {
            using var response = await browser.PostAsync("/api/auth/verify-email", new { userId, token, password = _password });
            await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "invalid-token");
            fingerprints.Add(await ProblemFingerprintAsync(response));
        }

        Assert.Single(fingerprints.Distinct(StringComparer.Ordinal));
        Assert.Empty(calls.Hashed);
        Assert.Equal(before, await database.ColumnAsync("SELECT CONCAT(Id, '|', PasswordHash, '|', EmailConfirmed, '|', SecurityStamp) FROM [identity].Users ORDER BY Id"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog"));
    }

    [Fact]
    public async Task D054_a_stamp_change_between_the_token_check_and_the_update_is_invalid_token_and_sets_no_password()
    {
        var commands = new DbCommandLog();
        await using var host = new AuthHostFactory(database, commands: commands);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        commands.BeforeEachUpdate(() => database.ExecuteAsync(
            "UPDATE [identity].Users SET SecurityStamp = 'CHANGED-IN-BETWEEN' WHERE Id = @id", ("@id", link.UserId)));

        using var response = await VerifyAsync(browser, link);

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "invalid-token");
        Assert.Equal("|0|CHANGED-IN-BETWEEN", await database.ScalarAsync<string>(
            "SELECT CONCAT(PasswordHash, '|', EmailConfirmed, '|', SecurityStamp) FROM [identity].Users"));
    }

    [Theory]
    [InlineData("            ")] // 12 spaces
    [InlineData("\t\t\t\t\t\t\t\t\t\t\t\t")]
    [InlineData("short-11-ch")]
    [InlineData("129")]
    [InlineData("")]
    [InlineData(null)]
    public async Task B1_an_invalid_password_is_400_validation_before_the_link_is_looked_at(string? password)
    {
        if (password == "129")
        {
            password = new string('p', 129);
        }

        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        var stamp = await StampAsync(link.UserId);

        var fingerprints = new List<string>();
        foreach (var (userId, token) in new[] { (link.UserId.ToString(), link.Token), (Guid.NewGuid().ToString(), "garbage") })
        {
            using var response = await browser.PostAsync("/api/auth/verify-email", new { userId, token, password });
            var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
            Assert.Equal(["password"], ErrorKeys(problem));
            fingerprints.Add(await ProblemFingerprintAsync(response));
        }

        Assert.Single(fingerprints.Distinct(StringComparer.Ordinal));
        Assert.Empty(calls.Hashed);
        Assert.Equal(stamp, await StampAsync(link.UserId));

        // The link was not used up.
        using var verify = await VerifyAsync(browser, link);
        Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
    }

    [Fact]
    public async Task B1_a_password_with_surrounding_spaces_is_kept_as_typed()
    {
        const string padded = "  Correct-Horse-12  ";
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        using (var verify = await VerifyAsync(browser, link, padded))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        using (var trimmed = await browser.LoginAsync("ada@example.test", padded.Trim()))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, trimmed.StatusCode);
        }

        using var asTyped = await browser.LoginAsync("ada@example.test", padded);
        Assert.Equal(HttpStatusCode.OK, asTyped.StatusCode);
    }

    [Fact]
    public async Task B014_verify_email_needs_the_xsrf_token()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");

        using var response = await browser.SendAsync(HttpMethod.Post, "/api/auth/verify-email", new { userId = link.UserId, token = link.Token, password = _password });

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
        Assert.False(await database.ScalarAsync<bool>("SELECT EmailConfirmed FROM [identity].Users"));
    }

    // --- AC 6: sign-in before the registration is finished ---------------------------------------------------------

    [Fact]
    public async Task D054_signing_in_to_an_unfinished_registration_is_the_wrong_password_failure_with_the_same_work()
    {
        await database.InsertUserAsync("agent@example.test", passwordHash: Hash(_password));
        var calls = new HasherCalls();
        var commands = new DbCommandLog();
        await using var host = new AuthHostFactory(database, hasherCalls: calls, commands: commands);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        await RegisterAndGetLinkAsync(browser, "pending@example.test");

        // The dummy hash is made once per process, on its first use (DummyPasswordHash): make it before measuring.
        _ = await LoginWorkAsync(host, commands, calls, "nobody@example.test", _otherPassword);

        var wrong = await LoginWorkAsync(host, commands, calls, "agent@example.test", _otherPassword);
        var unfinished = await LoginWorkAsync(host, commands, calls, "pending@example.test", _otherPassword);

        Assert.Equal(wrong, unfinished);
        Assert.Equal(["SELECT", "BEGIN TRANSACTION", "UPDATE", "INSERT", "COMMIT", $"verified {_otherPassword.Length}"], unfinished);
        Assert.Equal(1, await database.ScalarAsync<int>("SELECT AccessFailedCount FROM [identity].Users WHERE Email = 'pending@example.test'"));
        Assert.Equal(3, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog WHERE EventType = 'LoginFailed'"));
    }

    // --- AC 4: resend-verification -------------------------------------------------------------------------------

    [Fact]
    public async Task B014_resend_queues_a_link_only_for_an_active_unverified_account_and_always_answers_the_same_202()
    {
        await database.InsertUserAsync("pending@example.test", kind: "Requester", emailConfirmed: false);
        await database.InsertUserAsync("verified@example.test", kind: "Requester", passwordHash: Hash(_password));
        await database.InsertUserAsync("gone@example.test", kind: "Requester", isActive: false, emailConfirmed: false);
        var calls = new HasherCalls();
        await using var host = new AuthHostFactory(database, hasherCalls: calls);

        var fingerprints = new List<string>();
        foreach (var address in new[] { "pending@example.test", "verified@example.test", "nobody@example.test", "gone@example.test" })
        {
            var browser = await new Browser(host.CreateRawClient()).StartAsync();
            using var response = await browser.PostAsync("/api/auth/resend-verification", new { email = address });
            await AssertAcceptedAsync(response);
            fingerprints.Add(Fingerprint(response));
        }

        Assert.Single(fingerprints.Distinct(StringComparer.Ordinal));
        Assert.Equal(["VerifyEmail pending@example.test"], (await EmailsAsync()).Select(e => $"{e.Template} {e.ToAddress}"));
        Assert.Empty(calls.Hashed);
        Assert.Empty(calls.Verified);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    [InlineData(null)]
    public async Task B014_resend_rejects_only_a_malformed_email(string? email)
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.PostAsync("/api/auth/resend-verification", new { email });

        var problem = await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "validation");
        Assert.Equal(["email"], ErrorKeys(problem));
    }

    [Fact]
    public async Task B014_resend_needs_the_xsrf_token()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using var response = await browser.SendAsync(HttpMethod.Post, "/api/auth/resend-verification", new { email = "ada@example.test" });

        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery-failed");
    }

    // --- AC 5: emails -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task D055_VerifyEmail_asks_to_set_a_password_greets_neutrally_and_links_to_the_spa_for_24_hours()
    {
        await using var host = new AuthHostFactory(database, new() { ["App:PublicBaseUrl"] = "https://desk.example.test/app/" });
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using (var response = await RegisterAsync(browser, "ada@example.test", "<b>Visit evil.example</b> & \"Co\""))
        {
            await AssertAcceptedAsync(response);
        }

        var email = Assert.Single(await EmailsAsync());
        var link = VerificationLink(email);
        Assert.StartsWith($"https://desk.example.test/app/verify-email?userId={link.UserId}&token=", link.Url, StringComparison.Ordinal);
        Assert.Matches("^[A-Za-z0-9_-]+$", link.Token);
        Assert.Equal("Finish creating your ServiceDesk account", email.Subject);
        Assert.StartsWith("Hi,", email.TextBody, StringComparison.Ordinal);
        Assert.StartsWith("<p>Hi,</p>", email.HtmlBody, StringComparison.Ordinal);
        foreach (var body in new[] { email.TextBody, email.HtmlBody })
        {
            Assert.Contains("Set your password to finish creating your ServiceDesk account", body, StringComparison.Ordinal);
            Assert.Contains("The link expires in 24 hours.", body, StringComparison.Ordinal);
            Assert.DoesNotContain("evil", body, StringComparison.Ordinal);
            Assert.DoesNotContain("Visit", body, StringComparison.Ordinal);
        }

        Assert.Contains($"href=\"{link.Url.Replace("&", "&amp;", StringComparison.Ordinal)}\"", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B014_AccountAlreadyExists_has_no_token_links_to_sign_in_mentions_forgot_password_and_ignores_the_typed_name()
    {
        await database.InsertUserAsync("ada@example.test", kind: "Requester", displayName: "Ada & Co", passwordHash: Hash(_password));
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using (var response = await RegisterAsync(browser, "ada@example.test", "Click http://evil.example"))
        {
            await AssertAcceptedAsync(response);
        }

        var email = Assert.Single(await EmailsAsync());
        Assert.Equal(("AccountAlreadyExists", true), (email.Template, email.ContainsSecret));
        foreach (var body in new[] { email.TextBody, email.HtmlBody })
        {
            Assert.Contains($"{_developmentBaseUrl}/login", body, StringComparison.Ordinal);
            Assert.Contains("Forgot password", body, StringComparison.Ordinal);
            Assert.DoesNotContain("token", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("verify-email", body, StringComparison.Ordinal);
            Assert.DoesNotContain("evil", body, StringComparison.Ordinal);
        }

        Assert.Contains("Hi Ada & Co,", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Hi Ada &amp; Co,", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task B014_the_raw_token_and_password_appear_nowhere_but_the_queued_email_and_the_hash()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var link = await RegisterAndGetLinkAsync(browser, "ada@example.test");
        using (var resend = await browser.PostAsync("/api/auth/resend-verification", new { email = "ada@example.test" }))
        {
            await AssertAcceptedAsync(resend);
        }

        var resent = VerificationLink((await EmailsAsync())[^1]);
        using (var bad = await VerifyAsync(browser, link.UserId, link.Token + "x"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        using (var verify = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        Assert.NotEmpty(host.Logs.Entries);
        foreach (var secret in new[] { link.Token, resent.Token, link.Token[..40], _password })
        {
            Assert.All(host.Logs.Entries, e =>
            {
                Assert.DoesNotContain(secret, e.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, e.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
                Assert.All(e.Scope.Values, v => Assert.DoesNotContain(secret, v?.ToString() ?? string.Empty, StringComparison.Ordinal));
            });
        }

        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].AuthAuditLog"));
        Assert.Equal(0, await database.ScalarAsync<int>("SELECT COUNT(*) FROM [identity].UserTokens"));
        foreach (var outbox in await database.ColumnAsync("SELECT QUOTENAME(TABLE_SCHEMA) + '.' + QUOTENAME(TABLE_NAME) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'OutboxMessages'"))
        {
            Assert.Equal(0, await database.ScalarAsync<int>($"SELECT COUNT(*) FROM {outbox}"));
        }

        var emails = await EmailsAsync();
        Assert.Equal(2, emails.Count(e => e.TextBody.Contains(link.Token, StringComparison.Ordinal) || e.TextBody.Contains(resent.Token, StringComparison.Ordinal)));
        Assert.All(emails, e => Assert.DoesNotContain(link.Token, e.Subject + e.ToAddress, StringComparison.Ordinal));
        Assert.All(emails, e => Assert.DoesNotContain(_password, e.TextBody + e.HtmlBody, StringComparison.Ordinal));
    }

    // --- AC 1, 3, 4, 8: rate limits and authorization ----------------------------------------------------------------

    [Theory]
    [InlineData("/api/auth/register", RateLimitPolicies.AuthEmail)]
    [InlineData("/api/auth/verify-email", RateLimitPolicies.AuthToken)]
    [InlineData("/api/auth/resend-verification", RateLimitPolicies.AuthEmail)]
    public async Task B014_each_endpoint_is_anonymous_post_and_carries_its_rate_limit(string route, string policy)
    {
        await using var host = new AuthHostFactory(database);
        using var client = host.CreateRawClient();

        var endpoint = Assert.Single(
            host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>(),
            e => e.RoutePattern.RawText == route);
        Assert.Equal(policy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Null(endpoint.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Equal(["POST"], endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods);
    }

    [Fact]
    public async Task B014_register_and_resend_share_the_auth_email_limit_and_verify_has_its_own()
    {
        await using var host = new AuthHostFactory(database, new()
        {
            ["RateLimiting:auth-email:PermitLimit"] = "2",
            ["RateLimiting:auth-token:PermitLimit"] = "1",
        });
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        using (var first = await RegisterAsync(browser, "ada@example.test", "Ada"))
        {
            await AssertAcceptedAsync(first);
        }

        using (var second = await browser.PostAsync("/api/auth/resend-verification", new { email = "ada@example.test" }))
        {
            await AssertAcceptedAsync(second);
        }

        using (var limited = await RegisterAsync(browser, "bob@example.test", "Bob"))
        {
            await ProblemAssert.IsProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate-limited");
            Assert.NotNull(limited.Headers.RetryAfter);
        }

        var link = VerificationLink((await EmailsAsync())[0]);
        using (var verify = await VerifyAsync(browser, link))
        {
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        using var verifyLimited = await VerifyAsync(browser, link);
        await ProblemAssert.IsProblemAsync(verifyLimited, HttpStatusCode.TooManyRequests, "rate-limited");
    }

    // --- D-055: at most 3 self-service auth emails per address per hour --------------------------------------------

    [Fact]
    public async Task D055_a_4th_auth_email_to_one_address_within_an_hour_is_not_queued_and_the_response_is_unchanged()
    {
        var clock = new ManualTimeProvider(TimeProvider.System.GetUtcNow());
        await database.InsertUserAsync("pending@example.test", kind: "Requester", emailConfirmed: false);
        await database.InsertUserAsync("other@example.test", kind: "Requester", emailConfirmed: false);
        await using var host = new AuthHostFactory(database, new() { ["RateLimiting:auth-email:PermitLimit"] = "1000" }, time: clock);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();

        var fingerprints = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            using var response = i % 2 == 0
                ? await browser.PostAsync("/api/auth/resend-verification", new { email = "PENDING@example.test" })
                : await RegisterAsync(browser, "pending@example.test", "Ada");
            await AssertAcceptedAsync(response);
            fingerprints.Add($"{i % 2} {Fingerprint(response)}");
            clock.Advance(TimeSpan.FromMinutes(5));
        }

        Assert.Equal(2, fingerprints.Distinct(StringComparer.Ordinal).Count()); // One per endpoint: capped or not, the same.
        Assert.Equal(3, (await EmailsAsync()).Count(e => e.ToAddress == "pending@example.test"));

        // Per address, not global.
        using (var other = await browser.PostAsync("/api/auth/resend-verification", new { email = "other@example.test" }))
        {
            await AssertAcceptedAsync(other);
        }

        Assert.Single(await EmailsAsync(), e => e.ToAddress == "other@example.test");

        var capped = Assert.Single(host.Logs.Entries, e => e.Message.Contains("email was not queued", StringComparison.Ordinal));
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Information, capped.Level);
        Assert.DoesNotContain("pending", capped.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example.test", capped.Message, StringComparison.OrdinalIgnoreCase);

        // An hour after the first one, the window has room again.
        clock.Advance(TimeSpan.FromMinutes(41));
        using (var later = await browser.PostAsync("/api/auth/resend-verification", new { email = "pending@example.test" }))
        {
            await AssertAcceptedAsync(later);
        }

        Assert.Equal(4, (await EmailsAsync()).Count(e => e.ToAddress == "pending@example.test"));
    }

    [Fact]
    public async Task D055_a_capped_re_registration_leaves_an_earlier_link_working()
    {
        await using var host = new AuthHostFactory(database);
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        var first = await RegisterAndGetLinkAsync(browser, "ada@example.test", "Ada");
        for (var i = 0; i < 3; i++)
        {
            using var again = await RegisterAsync(browser, "ada@example.test", $"Mallory {i}");
            await AssertAcceptedAsync(again);
        }

        Assert.Equal(3, (await EmailsAsync()).Count); // The 4th registration was capped.

        using var verify = await VerifyAsync(browser, first);
        Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
    }

    [Fact]
    public async Task D055_invitations_are_not_capped_and_do_not_count()
    {
        await using var host = new AuthHostFactory(database);
        using var client = host.CreateRawClient();

        for (var i = 0; i < 5; i++)
        {
            await using var scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAuthEmailSender>().QueueAsync(
                new AuthEmail("ada@example.test", AuthEmailKind.Invitation, "Join", "text", "<p>html</p>"), Ct);
        }

        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        using (var response = await RegisterAsync(browser, "ada@example.test", "Ada"))
        {
            await AssertAcceptedAsync(response);
        }

        var emails = await EmailsAsync();
        Assert.Equal(5, emails.Count(e => e.Template == "Invitation"));
        Assert.Single(emails, e => e.Template == "VerifyEmail");
    }

    // --- helpers ------------------------------------------------------------------------------------------------------

    private static string Hash(string password) => new PasswordHasher<object>().HashPassword(new object(), password);

    private static Task<HttpResponseMessage> RegisterAsync(Browser browser, string email, string displayName) =>
        browser.PostAsync("/api/auth/register", new { email, displayName });

    private static Task<HttpResponseMessage> VerifyAsync(Browser browser, Link link, string password = _password) =>
        VerifyAsync(browser, link.UserId, link.Token, password);

    private static Task<HttpResponseMessage> VerifyAsync(Browser browser, Guid userId, string token, string password = _password) =>
        browser.PostAsync("/api/auth/verify-email", new { userId = userId.ToString(), token, password });

    private async Task<Link> RegisterAndGetLinkAsync(Browser browser, string email, string displayName = "Someone")
    {
        using (var response = await RegisterAsync(browser, email, displayName))
        {
            await AssertAcceptedAsync(response);
        }

        return VerificationLink((await EmailsAsync()).Last(e => e.ToAddress == email));
    }

    /// <summary>Starts <paramref name="count"/> browsers, then sends one request from each at the same moment.</summary>
    private static async Task<HttpResponseMessage[]> BurstAsync(AuthHostFactory host, int count, Func<Browser, int, Task<HttpResponseMessage>> send)
    {
        var browsers = new List<Browser>();
        for (var i = 0; i < count; i++)
        {
            browsers.Add(await new Browser(host.CreateRawClient()).StartAsync());
        }

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = browsers.Select((b, i) => Task.Run(
            async () =>
            {
                await start.Task;
                return await send(b, i);
            },
            Ct)).ToList();
        start.SetResult();
        return await Task.WhenAll(requests);
    }

    private static void DisposeAll(IEnumerable<HttpResponseMessage> responses)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    /// <summary>One failed sign-in's database commands, then what the hasher did, from a fresh browser.</summary>
    private static async Task<List<string>> LoginWorkAsync(AuthHostFactory host, DbCommandLog commands, HasherCalls calls, string email, string password)
    {
        var browser = await new Browser(host.CreateRawClient()).StartAsync();
        commands.Clear();
        calls.Verified.Clear();
        calls.Hashed.Clear();
        using var response = await browser.LoginAsync(email, password);
        await ProblemAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized, "invalid-credentials");
        return [.. commands.Entries, .. calls.Verified.Select(l => $"verified {l}"), .. calls.Hashed.Select(l => $"hashed {l}")];
    }

    /// <summary>202, no body, no content headers, no-store.</summary>
    private static async Task AssertAcceptedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Ct));
        Assert.Null(response.Content.Headers.ContentType);
        Assert.Null(response.Headers.Location);
        ProblemAssert.HasNoStore(response);
    }

    /// <summary>Status and every header except the per-request correlation ID.</summary>
    private static string Fingerprint(HttpResponseMessage response) =>
        $"{(int)response.StatusCode}\n" + string.Join("\n", response.Headers.Concat(response.Content.Headers)
            .Where(h => !h.Key.Equals("X-Correlation-Id", StringComparison.OrdinalIgnoreCase))
            .Select(h => $"{h.Key}: {string.Join(",", h.Value)}")
            .Order(StringComparer.Ordinal));

    /// <summary>The fingerprint plus the body without its trace ID.</summary>
    private static async Task<string> ProblemFingerprintAsync(HttpResponseMessage response)
    {
        var body = (await JsonAsync(response)).AsObject();
        body.Remove("traceId");
        var headers = Fingerprint(response).Split('\n').Where(h => !h.StartsWith("Content-Length", StringComparison.Ordinal));
        return $"{string.Join("\n", headers)}\n{body.ToJsonString()}";
    }

    private static async Task<JsonNode> JsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;

    private static string[] ErrorKeys(System.Text.Json.JsonElement problem) =>
        [.. problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private Task<Guid> UserIdAsync(string email) =>
        database.ScalarAsync<Guid>("SELECT Id FROM [identity].Users WHERE NormalizedEmail = UPPER(@email)", ("@email", email));

    private Task<string> StampAsync(Guid id) =>
        database.ScalarAsync<string>("SELECT SecurityStamp FROM [identity].Users WHERE Id = @id", ("@id", id));

    /// <summary>"PasswordHash|DisplayName|EmailConfirmed" (an empty hash when there is none).</summary>
    private Task<string> UserStateAsync(Guid id) =>
        database.ScalarAsync<string>(
            "SELECT CONCAT(PasswordHash, '|', DisplayName, '|', EmailConfirmed) FROM [identity].Users WHERE Id = @id", ("@id", id));

    private async Task<List<QueuedEmail>> EmailsAsync()
    {
        var rows = await database.ColumnAsync(
            """
            SELECT (SELECT Template, ToAddress, Subject, TextBody, HtmlBody, ContainsSecret FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
            FROM notifications.EmailMessages ORDER BY Id
            """);
        return [.. rows.Select(r => System.Text.Json.JsonSerializer.Deserialize<QueuedEmail>(r, System.Text.Json.JsonSerializerOptions.Web)!)];
    }

    private static Link VerificationLink(QueuedEmail email)
    {
        var match = LinkPattern().Match(email.TextBody);
        Assert.True(match.Success, "No verification link in the email.");
        return new Link(match.Value, Guid.Parse(match.Groups["user"].Value), match.Groups["token"].Value);
    }

    [GeneratedRegex(@"https?://\S+/verify-email\?userId=(?<user>[0-9a-f-]{36})&token=(?<token>[A-Za-z0-9_-]+)")]
    private static partial Regex LinkPattern();

    private sealed record QueuedEmail(string Template, string ToAddress, string Subject, string TextBody, string HtmlBody, bool ContainsSecret);

    private sealed record Link(string Url, Guid UserId, string Token);
}
