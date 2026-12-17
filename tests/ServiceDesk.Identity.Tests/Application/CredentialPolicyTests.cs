using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ServiceDesk.Identity.Domain;

namespace ServiceDesk.Identity.Tests.Application;

/// <summary>SECURITY §2.2 (D-015) as the module configures ASP.NET Core Identity.</summary>
public sealed class CredentialPolicyTests : IDisposable
{
    private readonly ServiceProvider _services = IdentityServices.Build();
    private readonly IServiceScope _scope;

    public CredentialPolicyTests() => _scope = _services.CreateScope();

    private UserManager<User> Users => _scope.ServiceProvider.GetRequiredService<UserManager<User>>();

    [Theory]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(128)]
    public async Task D015_a_password_of_12_to_128_characters_is_accepted(int length) =>
        Assert.True((await Users.ValidatePasswordAsync(new string('a', length))).Succeeded);

    [Fact]
    public async Task D015_a_password_of_11_characters_is_rejected_as_too_short()
    {
        var result = await Users.ValidatePasswordAsync(new string('a', 11));

        Assert.Equal(["PasswordTooShort"], result.Errors.Select(e => e.Code));
    }

    [Fact]
    public async Task D015_a_password_of_129_characters_is_rejected_as_too_long()
    {
        var result = await Users.ValidatePasswordAsync(new string('a', 129));

        Assert.Equal(["PasswordTooLong"], result.Errors.Select(e => e.Code));
    }

    // NIST SP 800-63B: length only; no digit, case or symbol rules.
    [Theory]
    [InlineData("alllowercase")]
    [InlineData("ALLUPPERCASE")]
    [InlineData("123456789012")]
    [InlineData("correct horse")]
    public async Task D015_there_are_no_composition_rules(string password) =>
        Assert.True((await Users.ValidatePasswordAsync(password)).Succeeded);

    [Fact]
    public void D015_lockout_after_5_failures_for_15_minutes_is_on_for_new_users()
    {
        var lockout = _services.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;

        Assert.Equal(5, lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), lockout.DefaultLockoutTimeSpan);
        Assert.True(lockout.AllowedForNewUsers);
        Assert.True(Users.SupportsUserLockout);
    }

    [Fact]
    public void D015_emails_are_unique()
    {
        Assert.True(_services.GetRequiredService<IOptions<IdentityOptions>>().Value.User.RequireUniqueEmail);
        Assert.True(Users.SupportsUserEmail);
    }

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }
}
