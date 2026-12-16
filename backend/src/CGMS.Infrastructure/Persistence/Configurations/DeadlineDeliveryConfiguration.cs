using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class DeadlineDeliveryConfiguration : IEntityTypeConfiguration<DeadlineDelivery>
{
    public void Configure(EntityTypeBuilder<DeadlineDelivery> entity)
    {
        entity.HasKey(item => new { item.Kind, item.RecordId, item.Occurrence });
        entity.Property(item => item.Kind).HasConversion<string>().HasMaxLength(40);
        entity.Property(item => item.Reference).HasMaxLength(50);
        entity.HasIndex(item => item.LastAttemptAt);
    }
}
