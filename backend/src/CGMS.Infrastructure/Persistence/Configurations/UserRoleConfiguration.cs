using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> entity)
    {
        entity.HasIndex(grant => new { grant.UserId, grant.RoleId, grant.DepartmentId })
            .IsUnique();
        entity.HasIndex(grant => new { grant.UserId, grant.RoleId })
            .IsUnique()
            .HasFilter("\"DepartmentId\" IS NULL");
        entity.HasOne<User>()
            .WithMany()
            .HasForeignKey(grant => grant.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Role>()
            .WithMany()
            .HasForeignKey(grant => grant.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Department>()
            .WithMany()
            .HasForeignKey(grant => grant.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
