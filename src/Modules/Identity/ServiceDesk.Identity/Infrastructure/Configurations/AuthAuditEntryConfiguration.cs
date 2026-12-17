using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Identity.Infrastructure.Configurations;

/// <summary><c>identity.AuthAuditLog</c> (DATABASE §2, SECURITY §3).</summary>
internal sealed class AuthAuditEntryConfiguration : IEntityTypeConfiguration<AuthAuditEntry>
{
    public void Configure(EntityTypeBuilder<AuthAuditEntry> builder)
    {
        builder.ToTable("AuthAuditLog");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedOnAdd();

        // DATABASE §2 sets varchar(40) for this enum, wider than the usual 30.
        builder.HasStringEnum(e => e.EventType);
        builder.Property(e => e.EventType).HasMaxLength(AuthAuditEntry.EventTypeMaxLength);

        builder.Property(e => e.IpAddress).HasMaxLength(AuthAuditEntry.IpAddressMaxLength).IsUnicode(false);
        builder.Property(e => e.Details).HasColumnType("json");

        builder.HasIndex(e => new { e.TargetUserId, e.OccurredAt });
        builder.HasIndex(e => e.OccurredAt);

        builder.HasOne<User>().WithMany().HasForeignKey(e => e.ActorUserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.TargetUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
