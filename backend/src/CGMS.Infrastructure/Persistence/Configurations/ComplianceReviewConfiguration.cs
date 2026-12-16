using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class ComplianceReviewConfiguration : IEntityTypeConfiguration<ComplianceReview>
{
    public void Configure(EntityTypeBuilder<ComplianceReview> entity)
    {
        entity.Property(review => review.Decision).HasConversion<string>().HasMaxLength(32);
        entity.Property(review => review.Note).HasMaxLength(2000);
        entity.HasIndex(review => review.EvidenceId).IsUnique();
        entity.HasOne<ComplianceEvidence>().WithMany().HasForeignKey(review => review.EvidenceId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(review => review.ReviewerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
