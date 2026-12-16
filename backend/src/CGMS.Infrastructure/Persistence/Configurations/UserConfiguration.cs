using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> entity)
    {
        entity.Property(user => user.Email).HasMaxLength(254);
        entity.Property(user => user.NormalizedEmail).HasMaxLength(254);
        entity.Property(user => user.DisplayName).HasMaxLength(200);
        entity.Property(user => user.UniversityIssuer).HasMaxLength(500);
        entity.Property(user => user.UniversitySubject).HasMaxLength(255);
        entity.HasIndex(user => new { user.UniversityIssuer, user.UniversitySubject }).IsUnique();
        entity.HasIndex(user => user.Email).IsUnique();
        entity.HasIndex(user => user.NormalizedEmail).IsUnique();
        entity.HasOne<Department>()
            .WithMany()
            .HasForeignKey(user => user.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
