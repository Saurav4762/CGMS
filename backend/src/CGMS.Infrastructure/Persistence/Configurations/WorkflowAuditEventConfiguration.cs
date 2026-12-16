using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class WorkflowAuditEventConfiguration : IEntityTypeConfiguration<WorkflowAuditEvent>
{
    public void Configure(EntityTypeBuilder<WorkflowAuditEvent> entity)
    {
        entity.Property(item => item.ActorName).HasMaxLength(200);
        entity.Property(item => item.Workflow).HasMaxLength(20);
        entity.Property(item => item.Action).HasMaxLength(80);
        entity.Property(item => item.TargetType).HasMaxLength(20);
        entity.Property(item => item.Reference).HasMaxLength(50);
        entity.Property(item => item.Changes).HasColumnType("jsonb");
        entity.HasIndex(item => new { item.Workflow, item.Id });
        entity.HasIndex(item => new { item.Reference, item.Id });
    }
}
