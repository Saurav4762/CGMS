using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence;

public class CgmsDbContext(DbContextOptions<CgmsDbContext> options) : DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<ComplianceObligation> ComplianceObligations => Set<ComplianceObligation>();
    public DbSet<ComplianceTask> ComplianceTasks => Set<ComplianceTask>();
    public DbSet<ComplianceEvidence> ComplianceEvidence => Set<ComplianceEvidence>();
    public DbSet<ComplianceReview> ComplianceReviews => Set<ComplianceReview>();
    public DbSet<Grievance> Grievances => Set<Grievance>();
    public DbSet<GrievanceAssignment> GrievanceAssignments => Set<GrievanceAssignment>();
    public DbSet<GrievanceInvestigationNote> GrievanceInvestigationNotes => Set<GrievanceInvestigationNote>();
    public DbSet<GrievanceOutcomeProposal> GrievanceOutcomeProposals => Set<GrievanceOutcomeProposal>();
    public DbSet<GrievanceOutcomeReview> GrievanceOutcomeReviews => Set<GrievanceOutcomeReview>();
    public DbSet<GrievanceOutcomePublication> GrievanceOutcomePublications => Set<GrievanceOutcomePublication>();
    public DbSet<WorkflowAuditEvent> WorkflowAuditEvents => Set<WorkflowAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkflowAuditEvent>(entity =>
        {
            entity.Property(item => item.ActorName).HasMaxLength(200);
            entity.Property(item => item.Workflow).HasMaxLength(20);
            entity.Property(item => item.Action).HasMaxLength(80);
            entity.Property(item => item.TargetType).HasMaxLength(20);
            entity.Property(item => item.Reference).HasMaxLength(50);
            entity.Property(item => item.Changes).HasColumnType("jsonb");
            entity.HasIndex(item => new { item.Workflow, item.Id });
            entity.HasIndex(item => new { item.Reference, item.Id });
        });

        modelBuilder.Entity<Department>(entity =>
        {
            entity.Property(department => department.Name).HasMaxLength(200);
            entity.HasIndex(department => department.Name).IsUnique();
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(user => user.Email).HasMaxLength(254);
            entity.Property(user => user.NormalizedEmail).HasMaxLength(254);
            entity.Property(user => user.DisplayName).HasMaxLength(200);
            entity.HasIndex(user => user.Email).IsUnique();
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
            entity.HasOne<Department>()
                .WithMany()
                .HasForeignKey(user => user.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.Property(role => role.Name).HasMaxLength(100);
            entity.HasIndex(role => role.Name).IsUnique();
        });

        modelBuilder.Entity<UserRole>(entity =>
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
        });

        modelBuilder.Entity<ComplianceObligation>(entity =>
        {
            entity.Property(obligation => obligation.Title).HasMaxLength(250);
            entity.Property(obligation => obligation.SourceReference).HasMaxLength(500);
            entity.HasOne<Department>()
                .WithMany()
                .HasForeignKey(obligation => obligation.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ComplianceTask>(entity =>
        {
            entity.Property(task => task.Status).HasConversion<string>().HasMaxLength(32).IsConcurrencyToken();
            entity.Property(task => task.ProgressNote).HasMaxLength(2000).IsConcurrencyToken();
            entity.HasIndex(task => new { task.OwnerId, task.DueDate });
            entity.HasOne<ComplianceObligation>()
                .WithMany()
                .HasForeignKey(task => task.ObligationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(task => task.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ComplianceEvidence>(entity =>
        {
            entity.Property(evidence => evidence.FileName).HasMaxLength(240);
            entity.Property(evidence => evidence.Note).HasMaxLength(2000);
            entity.HasIndex(evidence => new { evidence.TaskId, evidence.SubmittedAt });
            entity.HasOne<ComplianceTask>().WithMany().HasForeignKey(evidence => evidence.TaskId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(evidence => evidence.SubmittedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ComplianceReview>(entity =>
        {
            entity.Property(review => review.Decision).HasConversion<string>().HasMaxLength(32);
            entity.Property(review => review.Note).HasMaxLength(2000);
            entity.HasIndex(review => review.EvidenceId).IsUnique();
            entity.HasOne<ComplianceEvidence>().WithMany().HasForeignKey(review => review.EvidenceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(review => review.ReviewerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Grievance>(entity =>
        {
            entity.Property(grievance => grievance.Reference).HasMaxLength(50);
            entity.Property(grievance => grievance.Subject).HasMaxLength(250);
            entity.Property(grievance => grievance.Category).HasMaxLength(100);
            entity.Property(grievance => grievance.Status).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(grievance => grievance.Reference).IsUnique();
            entity.HasIndex(grievance => new { grievance.Status, grievance.SubmittedAt });
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(grievance => grievance.FilerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Department>()
                .WithMany()
                .HasForeignKey(grievance => grievance.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrievanceInvestigationNote>(entity =>
        {
            entity.Property(note => note.Text).HasMaxLength(4000);
            entity.HasIndex(note => new { note.GrievanceId, note.CreatedAt });
            entity.HasOne<Grievance>().WithMany().HasForeignKey(note => note.GrievanceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(note => note.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrievanceOutcomeProposal>(entity =>
        {
            entity.Property(proposal => proposal.Text).HasMaxLength(4000);
            entity.HasIndex(proposal => new { proposal.GrievanceId, proposal.SubmittedAt });
            entity.HasOne<Grievance>().WithMany().HasForeignKey(proposal => proposal.GrievanceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(proposal => proposal.ProposedById).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrievanceOutcomeReview>(entity =>
        {
            entity.Property(review => review.Feedback).HasMaxLength(4000);
            entity.HasIndex(review => review.ProposalId).IsUnique();
            entity.HasOne<GrievanceOutcomeProposal>().WithMany().HasForeignKey(review => review.ProposalId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(review => review.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrievanceOutcomePublication>(entity =>
        {
            entity.HasKey(publication => publication.GrievanceId);
            entity.Property(publication => publication.Message).HasMaxLength(4000);
            entity.HasOne<Grievance>().WithMany().HasForeignKey(publication => publication.GrievanceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<GrievanceOutcomeReview>().WithMany().HasForeignKey(publication => publication.ReviewId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(publication => publication.SharedById)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(publication => publication.ClosedById)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrievanceAssignment>(entity =>
        {
            entity.Property(assignment => assignment.Kind).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(assignment => new { assignment.GrievanceId, assignment.Kind })
                .IsUnique()
                .HasFilter("\"EndedAt\" IS NULL");
            entity.HasIndex(assignment => new { assignment.AssigneeId, assignment.EndedAt });
            entity.HasOne<Grievance>()
                .WithMany()
                .HasForeignKey(assignment => assignment.GrievanceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(assignment => assignment.AssigneeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(assignment => assignment.AssignedById)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
