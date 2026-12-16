using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceOutcomeReviewConfiguration : IEntityTypeConfiguration<GrievanceOutcomeReview>
{
    public void Configure(EntityTypeBuilder<GrievanceOutcomeReview> entity)
    {
        entity.Property(review => review.Feedback).HasMaxLength(4000);
        entity.HasIndex(review => review.ProposalId).IsUnique();
        entity.HasOne<GrievanceOutcomeProposal>().WithMany().HasForeignKey(review => review.ProposalId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(review => review.ReviewerId).OnDelete(DeleteBehavior.Restrict);
    }
}
