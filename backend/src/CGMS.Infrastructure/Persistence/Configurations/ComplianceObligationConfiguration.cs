using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class ComplianceObligationConfiguration : IEntityTypeConfiguration<ComplianceObligation>
{
    public void Configure(EntityTypeBuilder<ComplianceObligation> entity)
    {
        entity.Property(obligation => obligation.Title).HasMaxLength(250);
        entity.Property(obligation => obligation.SourceReference).HasMaxLength(500);
        entity.HasOne<Department>()
            .WithMany()
            .HasForeignKey(obligation => obligation.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
