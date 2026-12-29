using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class StaffInvitationConfiguration : IEntityTypeConfiguration<StaffInvitation>
{
    public void Configure(EntityTypeBuilder<StaffInvitation> entity)
    {
        entity.ToTable("StaffInvitations");
        entity.Property(item => item.Email).HasMaxLength(254);
        entity.Property(item => item.NormalizedEmail).HasMaxLength(254);
        entity.Property(item => item.TokenHash).HasMaxLength(64).IsConcurrencyToken();
        entity.HasOne<Department>().WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Role>().WithMany().HasForeignKey(item => item.RoleId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(item => item.NormalizedEmail).IsUnique();
        entity.HasIndex(item => item.TokenHash).IsUnique();
    }
}
