using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServiceDesk.Directory.Domain;

namespace ServiceDesk.Directory.Infrastructure.Configurations;

internal sealed class TeamMembershipConfiguration : IEntityTypeConfiguration<TeamMembership>
{
    public void Configure(EntityTypeBuilder<TeamMembership> builder)
    {
        builder.ToTable("TeamMemberships");
        builder.HasKey(m => new { m.TeamId, m.UserId });
        builder.HasOne<Team>().WithMany().HasForeignKey(m => m.TeamId).OnDelete(DeleteBehavior.NoAction);

        // UserId points to identity.Users: a cross-module reference, so no foreign key (D-021).
        // The per-request lookup "which teams does this user belong to or lead" (DATABASE §3).
        builder.HasIndex(m => m.UserId).IncludeProperties(m => m.IsLead);
    }
}
