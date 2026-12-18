using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceDesk.Notifications.Domain;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Notifications.Infrastructure.Configurations;

/// <summary><c>notifications.EmailMessages</c> (DATABASE §6).</summary>
internal sealed class EmailMessageConfiguration : IEntityTypeConfiguration<EmailMessage>
{
    public const string QueueIndex = "IX_EmailMessages_Status_NextAttemptAt";

    public void Configure(EntityTypeBuilder<EmailMessage> builder)
    {
        builder.ToTable("EmailMessages");
        builder.HasStringEnum(m => m.Status);
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedOnAdd(); // bigint IDENTITY
        builder.Property(m => m.Template).HasMaxLength(EmailMessage.TemplateMaxLength).IsUnicode(false);
        builder.Property(m => m.ToAddress).HasMaxLength(EmailMessage.ToAddressMaxLength);
        builder.Property(m => m.Subject).HasMaxLength(EmailMessage.SubjectMaxLength);
        builder.Property(m => m.TextBody);
        builder.Property(m => m.HtmlBody);
        builder.Property(m => m.LastError).HasMaxLength(EmailMessage.LastErrorMaxLength);

        // Idempotent event handlers (ARCHITECTURE §3.3): one email per event, template and address.
        builder.HasIndex(m => new { m.SourceEventId, m.Template, m.ToAddress })
            .IsUnique()
            .HasFilter("[SourceEventId] IS NOT NULL")
            .HasDatabaseName(EmailMessage.SourceEventDedupeIndex);

        // The sender's queue.
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt })
            .HasFilter("[Status] = 'Pending'")
            .HasDatabaseName(QueueIndex);
    }
}
