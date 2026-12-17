using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class StudentRosterEntryConfiguration : IEntityTypeConfiguration<StudentRosterEntry>
{
    public void Configure(EntityTypeBuilder<StudentRosterEntry> entity)
    {
        entity.ToTable("StudentRosterEntries", table =>
            table.HasCheckConstraint("CK_StudentRosterEntries_StudentNumber", "\"StudentNumber\" BETWEEN 1000 AND 9999"));
        entity.Property(item => item.DisplayName).HasMaxLength(200);
        entity.Property(item => item.Email).HasMaxLength(254);
        entity.Property(item => item.NormalizedEmail).HasMaxLength(254);
        entity.Property(item => item.CodeHash).HasMaxLength(256);
        entity.Property(item => item.VerificationVersion).IsConcurrencyToken();
        entity.HasIndex(item => item.StudentNumber).IsUnique();
        entity.HasIndex(item => item.NormalizedEmail).IsUnique();
        entity.HasOne<Department>().WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
