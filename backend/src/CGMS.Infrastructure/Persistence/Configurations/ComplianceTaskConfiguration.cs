using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class ComplianceTaskConfiguration : IEntityTypeConfiguration<ComplianceTask>
{
    public void Configure(EntityTypeBuilder<ComplianceTask> entity)
    {
        entity.Property(task => task.Status).HasConversion<string>().HasMaxLength(32).IsConcurrencyToken();
        entity.Property(task => task.ProgressNote).HasMaxLength(2000).IsConcurrencyToken();
        entity.Property(task => task.OwnerId).IsConcurrencyToken();
        entity.HasIndex(task => new { task.OwnerId, task.DueDate });
        entity.HasOne<ComplianceObligation>()
            .WithMany()
            .HasForeignKey(task => task.ObligationId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(task => task.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
