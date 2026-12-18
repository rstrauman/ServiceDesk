using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.Notifications.Infrastructure;
using ServiceDesk.Notifications.Infrastructure.Configurations;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Notifications.Tests.Infrastructure;

/// <summary>B-013 AC 1: the EF model behind <c>notifications.EmailMessages</c> (DATABASE §1, §6). No database needed.</summary>
public sealed class NotificationsModelTests
{
    // The design-time model keeps everything configured (provider types, CHECK constraints).
    private static readonly IModel _model = CreateContext().GetService<IDesignTimeModel>().Model;
    private static readonly IEntityType _email = _model.FindEntityType(typeof(EmailMessage))!;

    [Fact]
    public void B013_EmailMessages_is_the_only_table_and_lives_in_the_notifications_schema()
    {
        var entity = Assert.Single(_model.GetEntityTypes());
        Assert.Equal("EmailMessages", entity.GetTableName());
        Assert.Equal("notifications", entity.GetSchema());
    }

    [Fact]
    public void B013_Status_is_a_varchar_30_with_a_CHECK_constraint()
    {
        var status = _email.FindProperty(nameof(EmailMessage.Status))!;
        var check = Assert.Single(_email.GetCheckConstraints());

        Assert.Equal("varchar(30)", status.GetColumnType());
        Assert.Equal("CK_EmailMessages_Status", check.Name);
        Assert.Equal("[Status] IN ('Pending', 'Sent', 'Failed')", check.Sql);
    }

    [Fact]
    public void B013_dedupe_index_name_is_the_constant_handlers_rely_on()
    {
        var dedupe = Assert.Single(_email.GetIndexes(), i => i.IsUnique);

        Assert.Equal(EmailMessage.SourceEventDedupeIndex, dedupe.GetDatabaseName());
        Assert.Equal(["SourceEventId", "Template", "ToAddress"], dedupe.Properties.Select(p => p.Name));
        Assert.Equal("[SourceEventId] IS NOT NULL", dedupe.GetFilter());

        var queue = Assert.Single(_email.GetIndexes(), i => !i.IsUnique);
        Assert.Equal(EmailMessageConfiguration.QueueIndex, queue.GetDatabaseName());
        Assert.Equal(["Status", "NextAttemptAt"], queue.Properties.Select(p => p.Name));
        Assert.Equal("[Status] = 'Pending'", queue.GetFilter());
    }

    [Fact]
    public void B013_Id_is_bigint_identity_and_DateTimes_are_UTC_datetime2_3()
    {
        var id = _email.FindProperty(nameof(EmailMessage.Id))!;
        Assert.Equal("bigint", id.GetColumnType());
        Assert.Equal(ValueGenerated.OnAdd, id.ValueGenerated);

        var dates = _email.GetProperties().Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?)).ToList();
        Assert.Equal(["CreatedAt", "NextAttemptAt", "SentAt"], dates.Select(p => p.Name).Order());
        Assert.All(dates, p => Assert.Equal("datetime2(3)", p.GetColumnType()));
    }

    private static NotificationsDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>().UseSqlServer(sql => sql.UseCompatibilityLevel(170)).Options);
}
