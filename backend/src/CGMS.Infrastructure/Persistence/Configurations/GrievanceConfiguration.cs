using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceConfiguration : IEntityTypeConfiguration<Grievance>
{
    public void Configure(EntityTypeBuilder<Grievance> entity)
    {
        entity.ToTable("Grievances", table => table.HasCheckConstraint("CK_Grievances_OneFiler",
            "num_nonnulls(\"FilerId\", \"StudentRosterEntryId\") = 1"));
        entity.HasOne<StudentRosterEntry>().WithMany().HasForeignKey(grievance => grievance.StudentRosterEntryId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.Property(grievance => grievance.Reference).HasMaxLength(50);
        entity.Property(grievance => grievance.Subject).HasMaxLength(250);
        entity.Property(grievance => grievance.Category).HasMaxLength(100);
        entity.Property(grievance => grievance.Status).HasConversion<string>().HasMaxLength(32);
        entity.HasIndex(grievance => grievance.Reference).IsUnique();
        entity.HasIndex(grievance => new { grievance.Status, grievance.SubmittedAt });
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(grievance => grievance.FilerId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Department>()
            .WithMany()
            .HasForeignKey(grievance => grievance.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
