using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceOutcomePublicationConfiguration : IEntityTypeConfiguration<GrievanceOutcomePublication>
{
    public void Configure(EntityTypeBuilder<GrievanceOutcomePublication> entity)
    {
        entity.HasKey(publication => publication.GrievanceId);
        entity.Property(publication => publication.Message).HasMaxLength(4000);
        entity.HasOne<Grievance>().WithMany().HasForeignKey(publication => publication.GrievanceId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<GrievanceOutcomeReview>().WithMany().HasForeignKey(publication => publication.ReviewId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(publication => publication.SharedById)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(publication => publication.ClosedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
