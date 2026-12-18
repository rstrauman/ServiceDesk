using Microsoft.Extensions.DependencyInjection;
using ServiceDesk.Notifications.Application;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Tests.Domain;
using ServiceDesk.Notifications.Tests.Fakes;

namespace ServiceDesk.Notifications.Tests.Application;

/// <summary>B-013 AC 7: the retention job runs at startup and then daily, with a 30-day cutoff (both configurable). The SQL filter is covered by the integration tests.</summary>
public sealed class EmailRetentionJobTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task B013_retention_runs_at_startup_then_every_interval_with_the_configured_cutoff()
    {
        var store = new FakeEmailStore();
        var time = new ManualTimeProvider(_t0);
        var options = new EmailOptions { RetentionInterval = TimeSpan.FromHours(12), BodyRetention = TimeSpan.FromDays(7) };
        await using var services = new ServiceCollection().AddSingleton(store).AddScoped<IEmailStore>(sp => sp.GetRequiredService<FakeEmailStore>()).BuildServiceProvider();
        using var job = new EmailRetentionJob(
            services.GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Options.Options.Create(options), time, new ListLogger<EmailRetentionJob>());

        await job.StartAsync(TestContext.Current.CancellationToken);

        await SenderHarness.EventuallyAsync(
            () => store.Calls == 1 && time.PendingTimers.SequenceEqual([_t0 + TimeSpan.FromHours(12)]), () => $"startup run; calls {store.Calls}");
        Assert.Equal((_t0 - TimeSpan.FromDays(7)).UtcDateTime, store.LastCutoff);

        time.Advance(TimeSpan.FromHours(12) - TimeSpan.FromSeconds(1));
        Assert.Equal(1, store.Calls);
        time.Advance(TimeSpan.FromSeconds(1));
        await SenderHarness.EventuallyAsync(() => store.Calls == 2, () => $"second run; calls {store.Calls}");
        Assert.Equal((_t0 + TimeSpan.FromHours(12) - TimeSpan.FromDays(7)).UtcDateTime, store.LastCutoff);

        await job.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task D048_retention_clears_old_sent_and_failed_bodies_and_keeps_recent_and_pending_ones()
    {
        var store = new FakeEmailStore();
        var time = new ManualTimeProvider(_t0);
        var old = EmailMessageTests.Message();
        old.MarkSent(_t0.UtcDateTime.AddDays(-31));
        var recent = EmailMessageTests.Message();
        recent.MarkSent(_t0.UtcDateTime.AddDays(-29));
        var pending = EmailMessageTests.Message();
        var oldFailed = EmailMessage.Create("AgentReplied", "f@example.test", "s", "t", "h", false, null, new ManualTimeProvider(_t0.AddDays(-31)));
        oldFailed.RecordFailedAttempt("x", _t0.UtcDateTime.AddDays(-31), EmailRetrySchedule.Default, maxAttempts: 1);
        var recentFailed = EmailMessage.Create("AgentReplied", "f@example.test", "s", "t", "h", false, null, new ManualTimeProvider(_t0.AddDays(-29)));
        recentFailed.RecordFailedAttempt("x", _t0.UtcDateTime.AddDays(-29), EmailRetrySchedule.Default, maxAttempts: 1);
        await store.AddAsync([old, recent, pending, oldFailed, recentFailed], TestContext.Current.CancellationToken);
        await using var services = new ServiceCollection().AddSingleton(store).AddScoped<IEmailStore>(sp => sp.GetRequiredService<FakeEmailStore>()).BuildServiceProvider();
        using var job = new EmailRetentionJob(
            services.GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Options.Options.Create(new EmailOptions()), time, new ListLogger<EmailRetentionJob>());

        await job.RunOnceAsync(TestContext.Current.CancellationToken);

        Assert.Null(old.TextBody);
        Assert.Null(old.HtmlBody);
        Assert.Equal(EmailStatus.Sent, old.Status);
        Assert.NotNull(recent.TextBody);
        Assert.NotNull(pending.TextBody);
        Assert.Null(oldFailed.TextBody);
        Assert.Null(oldFailed.HtmlBody);
        Assert.Equal(EmailStatus.Failed, oldFailed.Status);
        Assert.NotNull(recentFailed.TextBody);
    }
}
