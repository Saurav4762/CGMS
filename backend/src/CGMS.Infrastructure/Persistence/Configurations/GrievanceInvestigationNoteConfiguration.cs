using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CGMS.Infrastructure.Persistence.Configurations;

internal sealed class GrievanceInvestigationNoteConfiguration : IEntityTypeConfiguration<GrievanceInvestigationNote>
{
    public void Configure(EntityTypeBuilder<GrievanceInvestigationNote> entity)
    {
        entity.Property(note => note.Text).HasMaxLength(4000);
        entity.HasIndex(note => new { note.GrievanceId, note.CreatedAt });
        entity.HasOne<Grievance>().WithMany().HasForeignKey(note => note.GrievanceId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<User>().WithMany().HasForeignKey(note => note.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
