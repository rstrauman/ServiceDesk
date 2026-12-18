using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceDesk.Identity.Domain;
using ServiceDesk.SharedKernel.Persistence;

namespace ServiceDesk.Identity.Infrastructure.Configurations;

/// <summary><c>identity.Invitations</c> (DATABASE §2).</summary>
internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    /// <summary>Staff invitations carry roles and no organization; requester invitations carry no roles.</summary>
    public const string KindRolesOrganizationCheck = "CK_Invitations_KindRolesOrganization";

    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("Invitations", t => t.HasCheckConstraint(
            KindRolesOrganizationCheck,
            "([Kind] = 'Staff' AND [Roles] IS NOT NULL AND [OrganizationId] IS NULL) OR ([Kind] = 'Requester' AND [Roles] IS NULL)"));
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedOnAdd();
        builder.Property(i => i.Email).HasMaxLength(Invitation.EmailMaxLength);
        builder.HasStringEnum(i => i.Kind);
        builder.Property(i => i.Roles).HasMaxLength(Invitation.RolesMaxLength).IsUnicode(false);
        builder.Property(i => i.TokenHash).HasColumnType($"binary({InvitationToken.HashLength})").HasMaxLength(InvitationToken.HashLength).IsFixedLength();
        builder.Ignore(i => i.StaffRoles);

        builder.HasIndex(i => i.TokenHash).IsUnique();
        builder.HasIndex(i => i.Email).HasFilter("[AcceptedAt] IS NULL AND [RevokedAt] IS NULL");

        builder.HasOne<User>().WithMany().HasForeignKey(i => i.CreatedById).OnDelete(DeleteBehavior.NoAction);
    }
}
