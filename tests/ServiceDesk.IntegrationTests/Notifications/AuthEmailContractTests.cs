using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.IntegrationTests.Sql;
using ServiceDesk.Notifications.Contracts;

namespace ServiceDesk.IntegrationTests.Notifications;

/// <summary>B-013 AC 2 (D-047): the auth-email contract, resolved from DI as Identity will resolve it.</summary>
[Collection(NotificationsCollectionDefinition.Name)]
public sealed class AuthEmailContractTests(NotificationsDatabase database) : IAsyncLifetime
{
    private ServiceProvider? _services;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await database.ResetAsync();
        _services = ModuleServices.Build(database.ConnectionString);
    }

    public async ValueTask DisposeAsync() => await _services!.DisposeAsync();

    [Fact]
    public async Task D047_auth_email_is_stored_directly_as_a_pending_secret_without_a_source_event()
    {
        var template = new EmailTemplate(
            "PasswordReset", "Reset your ServiceDesk password", "Hi {{Name}}, reset: {{Link}}", "<p>Hi {{Name}}, <a href=\"{{Link}}\">reset</a></p>");
        var content = template.Render(new Dictionary<string, string?> { ["Name"] = "Ada <3", ["Link"] = "https://sd.example.test/reset?token=abc&u=1" });

        await using (var scope = _services!.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAuthEmailSender>()
                .QueueAsync(AuthEmail.From("ada@example.test", AuthEmailKind.PasswordReset, content), Ct);
        }

        var row = Assert.Single(await database.EmailsAsync());
        Assert.Equal("PasswordReset", row.Template);
        Assert.Equal("ada@example.test", row.ToAddress);
        Assert.Equal("Reset your ServiceDesk password", row.Subject);
        Assert.Equal("Hi Ada <3, reset: https://sd.example.test/reset?token=abc&u=1", row.TextBody);
        Assert.Equal("<p>Hi Ada &lt;3, <a href=\"https://sd.example.test/reset?token=abc&amp;u=1\">reset</a></p>", row.HtmlBody);
        Assert.Equal("Pending", row.Status);
        Assert.True(row.ContainsSecret);
        Assert.Null(row.SourceEventId);
        Assert.Equal(0, row.Attempts);
        Assert.Equal(row.CreatedAt, row.NextAttemptAt);
        Assert.Null(row.SentAt);
    }

    [Fact]
    public async Task D047_invalid_auth_email_stores_nothing()
    {
        await using var scope = _services!.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<IAuthEmailSender>();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sender.QueueAsync(new AuthEmail("ada@example.test\r\nBcc: eve@example.test", AuthEmailKind.Invitation, "Join", "t", "h"), Ct));

        Assert.Empty(await database.EmailsAsync());
    }
}
