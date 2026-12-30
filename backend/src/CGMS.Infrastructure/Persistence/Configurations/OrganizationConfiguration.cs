using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> entity)
    {
        entity.HasKey(item => item.Slug);
        entity.Property(item => item.Slug).HasMaxLength(48);
        entity.Property(item => item.Name).HasMaxLength(200);
        entity.Property(item => item.DatabaseName).HasMaxLength(63);
        entity.HasIndex(item => item.DatabaseName).IsUnique();
    }
}
