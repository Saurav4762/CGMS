using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceAssignmentConfiguration : IEntityTypeConfiguration<GrievanceAssignment>
{
    public void Configure(EntityTypeBuilder<GrievanceAssignment> entity)
    {
        entity.Property(assignment => assignment.Kind).HasConversion<string>().HasMaxLength(32);
        entity.HasIndex(assignment => new { assignment.GrievanceId, assignment.Kind })
            .IsUnique()
            .HasFilter("\"EndedAt\" IS NULL");
        entity.HasIndex(assignment => new { assignment.AssigneeId, assignment.EndedAt });
        entity.HasOne<Grievance>()
            .WithMany()
            .HasForeignKey(assignment => assignment.GrievanceId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(assignment => assignment.AssigneeId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(assignment => assignment.AssignedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
