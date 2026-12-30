using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence;

public class CgmsDbContext(DbContextOptions<CgmsDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<SuperAdminAccount> SuperAdminAccounts => Set<SuperAdminAccount>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<ComplianceObligation> ComplianceObligations => Set<ComplianceObligation>();
    public DbSet<ComplianceTask> ComplianceTasks => Set<ComplianceTask>();
    public DbSet<ComplianceEvidence> ComplianceEvidence => Set<ComplianceEvidence>();
    public DbSet<ComplianceReview> ComplianceReviews => Set<ComplianceReview>();
    public DbSet<Grievance> Grievances => Set<Grievance>();
    public DbSet<GrievanceCategory> GrievanceCategories => Set<GrievanceCategory>();
    public DbSet<GrievanceAssignment> GrievanceAssignments => Set<GrievanceAssignment>();
    public DbSet<GrievanceInvestigationNote> GrievanceInvestigationNotes => Set<GrievanceInvestigationNote>();
    public DbSet<GrievanceOutcomeProposal> GrievanceOutcomeProposals => Set<GrievanceOutcomeProposal>();
    public DbSet<GrievanceOutcomeReview> GrievanceOutcomeReviews => Set<GrievanceOutcomeReview>();
    public DbSet<GrievanceOutcomePublication> GrievanceOutcomePublications => Set<GrievanceOutcomePublication>();
    public DbSet<WorkflowAuditEvent> WorkflowAuditEvents => Set<WorkflowAuditEvent>();
    public DbSet<WorkflowDeadlinePolicy> WorkflowDeadlinePolicies => Set<WorkflowDeadlinePolicy>();
    public DbSet<DeadlineDelivery> DeadlineDeliveries => Set<DeadlineDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CgmsDbContext).Assembly);
}
