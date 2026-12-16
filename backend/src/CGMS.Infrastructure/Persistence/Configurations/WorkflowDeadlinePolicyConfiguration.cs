using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class WorkflowDeadlinePolicyConfiguration : IEntityTypeConfiguration<WorkflowDeadlinePolicy>
{
    public void Configure(EntityTypeBuilder<WorkflowDeadlinePolicy> entity)
    {
        entity.Property(item => item.Id).ValueGeneratedNever();
        entity.Property(item => item.TimeZoneId).HasMaxLength(100);
        entity.HasData(new WorkflowDeadlinePolicy { Id = WorkflowDeadlinePolicy.DefaultId });
    }
}
