using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ServiceDesk.Identity.Infrastructure.Configurations;

/// <summary>
/// <c>identity.DataProtectionKeys</c> (DATABASE §2, D-050): the key store's own entity, with the columns the package
/// defines (<c>Id</c> int identity, <c>FriendlyName</c> and <c>Xml</c> nvarchar(max) NULL).
/// </summary>
internal sealed class DataProtectionKeyConfiguration : IEntityTypeConfiguration<DataProtectionKey>
{
    public void Configure(EntityTypeBuilder<DataProtectionKey> builder)
    {
        builder.ToTable("DataProtectionKeys");
        builder.HasKey(k => k.Id);
    }
}
