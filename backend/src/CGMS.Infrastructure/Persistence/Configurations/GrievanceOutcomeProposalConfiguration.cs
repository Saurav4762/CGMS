using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceOutcomeProposalConfiguration : IEntityTypeConfiguration<GrievanceOutcomeProposal>
{
    public void Configure(EntityTypeBuilder<GrievanceOutcomeProposal> entity)
    {
        entity.Property(proposal => proposal.Text).HasMaxLength(4000);
        entity.HasIndex(proposal => new { proposal.GrievanceId, proposal.SubmittedAt });
        entity.HasOne<Grievance>().WithMany().HasForeignKey(proposal => proposal.GrievanceId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(proposal => proposal.ProposedById).OnDelete(DeleteBehavior.Restrict);
    }
}
