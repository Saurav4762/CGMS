using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> entity)
    {
        entity.Property(department => department.Name).HasMaxLength(200);
        entity.Property(department => department.EscalationContactName).HasMaxLength(200).IsConcurrencyToken();
        entity.Property(department => department.EscalationContactEmail).HasMaxLength(254).IsConcurrencyToken();
        entity.HasIndex(department => department.Name).IsUnique();
    }
}
