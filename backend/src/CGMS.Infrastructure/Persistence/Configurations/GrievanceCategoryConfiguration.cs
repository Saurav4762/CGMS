using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceCategoryConfiguration : IEntityTypeConfiguration<GrievanceCategory>
{
    public void Configure(EntityTypeBuilder<GrievanceCategory> entity)
    {
        entity.Property(item => item.Name).HasMaxLength(100).IsConcurrencyToken();
        entity.Property(item => item.NormalizedName).HasMaxLength(100);
        entity.Property(item => item.IsActive).IsConcurrencyToken();
        entity.HasIndex(item => item.NormalizedName).IsUnique();
    }
}
