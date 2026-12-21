using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class StudentRosterEntryConfiguration : IEntityTypeConfiguration<StudentRosterEntry>
{
    public void Configure(EntityTypeBuilder<StudentRosterEntry> entity)
    {
        entity.ToTable("StudentRosterEntries");
        entity.Property(item => item.StudentNumber).HasMaxLength(StudentRosterEntry.StudentNumberMaxLength);
        entity.Property(item => item.Faculty).HasMaxLength(16);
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
