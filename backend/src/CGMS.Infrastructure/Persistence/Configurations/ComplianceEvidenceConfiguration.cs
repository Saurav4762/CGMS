using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class ComplianceEvidenceConfiguration : IEntityTypeConfiguration<ComplianceEvidence>
{
    public void Configure(EntityTypeBuilder<ComplianceEvidence> entity)
    {
        entity.Property(evidence => evidence.FileName).HasMaxLength(240);
        entity.Property(evidence => evidence.Note).HasMaxLength(2000);
        entity.HasIndex(evidence => new { evidence.TaskId, evidence.SubmittedAt });
        entity.HasOne<ComplianceTask>().WithMany().HasForeignKey(evidence => evidence.TaskId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(evidence => evidence.SubmittedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
