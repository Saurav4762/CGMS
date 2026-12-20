using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class SuperAdminAccountConfiguration : IEntityTypeConfiguration<SuperAdminAccount>
{
    public void Configure(EntityTypeBuilder<SuperAdminAccount> entity)
    {
        entity.ToTable("SuperAdminAccounts");
        entity.Property(account => account.Email).HasMaxLength(254);
        entity.Property(account => account.NormalizedEmail).HasMaxLength(254);
        entity.Property(account => account.DisplayName).HasMaxLength(200);
        entity.HasIndex(account => account.NormalizedEmail).IsUnique();
    }
}
