using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Identity.Application;
using ServiceDesk.Identity.Domain;
using ServiceDesk.Identity.Infrastructure;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.Identity.Tests.Application;

/// <summary>B-014 rules that need no database: input limits, <c>App:PublicBaseUrl</c>, the token provider and the emails.</summary>
public sealed class RegistrationRulesTests
{
    // --- input (AC 1) -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void D015_registration_passwords_are_12_to_128_characters_as_typed(int length, bool valid)
    {
        var errors = new Dictionary<string, string[]>();

        var password = AccountInput.Password(new string(' ', 1) + new string('p', length - 1), errors);

        Assert.Equal(valid, password is not null);
        Assert.Equal(valid ? [] : ["password"], errors.Keys);
    }

    [Theory]
    [InlineData("ada@example.test", true)]
    [InlineData("a.b+tag@sub.example.test", true)]
    [InlineData("ada@localhost", true)]
    [InlineData("ada", false)]
    [InlineData("ada@@example.test", false)]
    [InlineData("\"ada\"@example.test", false)]
    [InlineData("Ada <ada@example.test>", false)]
    [InlineData("ada@exa mple.test", false)]
    [InlineData("äda@example.test", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void B014_an_email_is_one_plain_ascii_address(string? email, bool valid) =>
        Assert.Equal(valid, AccountInput.IsValidEmail(email));

    [Fact]
    public void B014_an_email_is_at_most_256_characters()
    {
        Assert.True(AccountInput.IsValidEmail(new string('a', 243) + "@example.test"));
        Assert.False(AccountInput.IsValidEmail(new string('a', 244) + "@example.test"));
    }

    // B1 (security review): whatever AccountInput accepts, Identity's own validators accept too, so creating an account
    // can never fail on input where an existing email would not. Runs every registered validator from the real container.
    public static TheoryData<string> PasswordCases =>
    [
        new string(' ', 12),
        new string('\t', 12),
        new string('\u00a0', 12), // no-break spaces: whitespace to .NET
        " \t\r\n" + new string(' ', 10),
        new string('\u200b', 12), // zero-width spaces: not whitespace
        new string('a', 11),
        new string('a', 12),
        new string('a', 128),
        new string('a', 129),
        " leading-space",
        "trailing-space ",
        "inner space ok",
        "p\u00e4ssw\u00f6rt-\U0001F511x",
        new string('1', 12),
    ];

    [Theory]
    [MemberData(nameof(PasswordCases))]
    public async Task B1_AccountInput_and_Identity_agree_on_every_password(string password)
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        Assert.Contains(users.PasswordValidators, v => v is PasswordValidator<User>);
        Assert.Contains(users.PasswordValidators, v => v is MaximumLengthPasswordValidator);

        var accepted = AccountInput.Password(password, new Dictionary<string, string[]>()) is not null;
        var identityAccepts = (await users.ValidatePasswordAsync(password)).Succeeded;

        Assert.Equal(identityAccepts, accepted);
    }

    public static TheoryData<string> EmailCases =>
    [
        "ada@example.test",
        "ADA@EXAMPLE.TEST",
        "a.b+tag@sub.example.test",
        "o'neil@example.test",
        "!#$%&'*+-/=?^_`{|}~@example.test",
        "ada@localhost",
        "a@b",
        "ada.@example.test",
        ".ada@example.test",
        "ada..lovelace@example.test",
        "ada@-example.test",
        "ada@example..test",
        "ada@[127.0.0.1]",
        "ada@example.test.",
        "\"ada\"@example.test",
        "ada(comment)@example.test",
        "ada@example.test ",
        "jos\u00e9@example.test",
        "ada@ex\u00e4mple.test",
        new string('a', 243) + "@example.test",
        new string('a', 64) + "@" + new string('b', 63) + ".test",
    ];

    [Theory]
    [MemberData(nameof(EmailCases))]
    public async Task B1_every_email_and_display_name_AccountInput_accepts_passes_the_domain_and_Identitys_user_validators(string email)
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        Assert.NotEmpty(users.UserValidators);

        foreach (var name in new[] { "A", "  Ada  ", new string('n', 100), "\u00c5sa \U0001F600", "<b>&amp;</b>" })
        {
            var errors = new Dictionary<string, string[]>();
            if (AccountInput.Email(email, errors) is not { } validEmail || AccountInput.DisplayName(name, errors) is not { } validName)
            {
                continue;
            }

            var user = User.CreateRequester(validEmail, validName, organizationId: null, new FixedTimeProvider());
            foreach (var validator in users.UserValidators)
            {
                var result = await validator.ValidateAsync(users, user);
                Assert.True(result.Succeeded, $"Identity refused '{email}' / '{name}': {string.Join(", ", result.Errors.Select(e => e.Code))}");
            }
        }
    }

    [Fact]
    public void B1_a_password_is_never_trimmed()
    {
        var password = "  twelve-plus-chars  ";

        Assert.Same(password, AccountInput.Password(password, new Dictionary<string, string[]>()));
        Assert.Null(AccountInput.Password(new string(' ', 12), new Dictionary<string, string[]>()));
    }

    [Fact]
    public void B014_every_invalid_field_is_reported_under_its_camelCase_name()
    {
        var errors = new Dictionary<string, string[]>();

        Assert.Null(AccountInput.Email(" ", errors));
        Assert.Null(AccountInput.Password(null, errors));
        Assert.Null(AccountInput.DisplayName(new string('n', 101), errors));

        Assert.Equal(["email", "password", "displayName"], errors.Keys);
    }

    // --- App:PublicBaseUrl (AC 2) -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("Development", null, "http://localhost:4200")]
    [InlineData("Development", "http://localhost:4300/", "http://localhost:4300")]
    [InlineData("Production", "https://desk.example.test/app/", "https://desk.example.test/app")]
    public void B014_PublicBaseUrl_defaults_in_Development_only_and_drops_a_trailing_slash(string environment, string? configured, string expected)
    {
        using var services = ServicesWith(environment, configured);

        var options = services.GetRequiredService<IOptions<AppOptions>>().Value;

        Assert.Equal(expected, options.BaseUrl());
        Assert.Equal($"{expected}/login", options.Link("login"));
    }

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Staging", "")]
    [InlineData("Production", "http://desk.example.test")]
    [InlineData("Production", "desk.example.test")]
    [InlineData("Production", "https://desk.example.test/#x")]
    [InlineData("Development", "ftp://desk.example.test")]
    [InlineData("Development", "not a url")]
    public void B014_PublicBaseUrl_is_rejected_when_missing_outside_Development_or_not_a_plain_absolute_url(string environment, string? configured)
    {
        using var services = ServicesWith(environment, configured);

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<AppOptions>>().Value);

        Assert.StartsWith("App:PublicBaseUrl ", error.Message, StringComparison.Ordinal);
    }

    // --- the token provider (AC 2) ----------------------------------------------------------------------------------

    [Fact]
    public void D054_email_confirmation_uses_its_own_provider_not_the_default_one()
    {
        using var services = IdentityServices.Build();
        var tokens = services.GetRequiredService<IOptions<IdentityOptions>>().Value.Tokens;

        Assert.Equal(CredentialPolicy.EmailConfirmationTokenProvider, tokens.EmailConfirmationTokenProvider);
        Assert.NotEqual(tokens.EmailConfirmationTokenProvider, tokens.PasswordResetTokenProvider);
        Assert.Equal(typeof(EmailConfirmationTokenProvider), tokens.ProviderMap[CredentialPolicy.EmailConfirmationTokenProvider].ProviderType);
        Assert.Equal(TimeSpan.FromHours(24), CredentialPolicy.EmailVerificationTokenLifetime);
    }

    [Fact]
    public async Task D054_a_token_is_valid_for_24_hours_for_its_user_purpose_and_security_stamp_only()
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var clock = new SettableTimeProvider(FixedTimeProvider.Now);
        var provider = new EmailConfirmationTokenProvider(new EphemeralDataProtectionProvider(), clock);
        var ada = NewUser("ada@example.test");
        var bob = NewUser("bob@example.test");
        const string purpose = UserManager<User>.ConfirmEmailTokenPurpose;

        var token = await provider.GenerateAsync(purpose, users, ada);

        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        Assert.True(await provider.ValidateAsync(purpose, token, users, ada));
        Assert.False(await provider.ValidateAsync(purpose, token, users, bob));
        bob.SecurityStamp = ada.SecurityStamp; // Even with the same stamp, the user ID must match.
        Assert.False(await provider.ValidateAsync(purpose, token, users, bob));
        Assert.False(await provider.ValidateAsync("ResetPassword", token, users, ada));
        Assert.False(await provider.ValidateAsync(purpose, token[..^2] + (token[^2..] == "AA" ? "BB" : "AA"), users, ada));
        Assert.False(await provider.ValidateAsync(purpose, "!!", users, ada));
        Assert.False(await provider.ValidateAsync(purpose, string.Empty, users, ada));
        Assert.False(await provider.ValidateAsync(purpose, new string('A', EmailConfirmationTokenProvider.MaxTokenLength + 1), users, ada));

        clock.Now = FixedTimeProvider.Now.AddHours(24).AddTicks(-1);
        Assert.True(await provider.ValidateAsync(purpose, token, users, ada));
        clock.Now = FixedTimeProvider.Now.AddHours(24);
        Assert.False(await provider.ValidateAsync(purpose, token, users, ada));

        clock.Now = FixedTimeProvider.Now;
        ada.SecurityStamp = Guid.NewGuid().ToString();
        Assert.False(await provider.ValidateAsync(purpose, token, users, ada));
    }

    [Fact]
    public async Task D054_a_token_from_another_data_protection_purpose_is_invalid()
    {
        using var services = IdentityServices.Build();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var dataProtection = new EphemeralDataProtectionProvider();
        var provider = new EmailConfirmationTokenProvider(dataProtection, new FixedTimeProvider());
        var ada = NewUser("ada@example.test");

        // Identity's default provider protects with its own purpose: its tokens are never accepted here.
        var foreign = System.Buffers.Text.Base64Url.EncodeToString(dataProtection.CreateProtector("DataProtectorTokenProvider").Protect([1, 2, 3]));

        Assert.False(await provider.ValidateAsync(UserManager<User>.ConfirmEmailTokenPurpose, foreign, users, ada));
    }

    // --- emails (AC 5) ----------------------------------------------------------------------------------------------

    [Fact]
    public void B014_the_emails_encode_values_in_html_VerifyEmail_greets_neutrally_and_only_it_carries_the_token()
    {
        using var services = ServicesWith("Production", "https://desk.example.test");
        var emails = services.GetRequiredService<AccountEmails>();
        var user = NewUser("ada@example.test", "<i>Ada</i>");

        var verify = emails.VerifyEmail(user, "tok_en-123");
        var exists = emails.AccountAlreadyExists(user);

        Assert.Equal((AuthEmailKind.VerifyEmail, "ada@example.test"), (verify.Kind, verify.ToAddress));
        Assert.Contains($"https://desk.example.test/verify-email?userId={user.Id}&token=tok_en-123", verify.TextBody, StringComparison.Ordinal);
        Assert.Contains($"https://desk.example.test/verify-email?userId={user.Id}&amp;token=tok_en-123", verify.HtmlBody, StringComparison.Ordinal);
        Assert.StartsWith("Hi,", verify.TextBody, StringComparison.Ordinal); // D-055: a neutral greeting, never the name.
        Assert.DoesNotContain("Ada", verify.TextBody + verify.HtmlBody + verify.Subject, StringComparison.Ordinal);
        Assert.Contains("24 hours", verify.TextBody, StringComparison.Ordinal);
        Assert.Contains("&lt;i&gt;Ada&lt;/i&gt;", exists.HtmlBody, StringComparison.Ordinal);

        Assert.Equal((AuthEmailKind.AccountAlreadyExists, "ada@example.test"), (exists.Kind, exists.ToAddress));
        Assert.Contains("https://desk.example.test/login", exists.TextBody, StringComparison.Ordinal);
        Assert.Contains("Forgot password", exists.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("tok_en", exists.TextBody + exists.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<i>", exists.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("tok_en", verify.ToString(), StringComparison.Ordinal);
    }

    private static ServiceProvider ServicesWith(string environment, string? publicBaseUrl) =>
        IdentityServices.Build(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [AppOptions.PublicBaseUrlKey] = publicBaseUrl }).Build(),
            environment);

    private static User NewUser(string email, string displayName = "Someone")
    {
        var user = User.CreateRequester(email, displayName, organizationId: null, new FixedTimeProvider());
        user.Id = Guid.NewGuid();
        user.SecurityStamp = Guid.NewGuid().ToString();
        return user;
    }
}
