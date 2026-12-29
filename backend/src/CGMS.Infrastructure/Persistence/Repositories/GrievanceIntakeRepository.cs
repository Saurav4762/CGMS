using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class GrievanceIntakeRepository(IWorkflowStore database) : IGrievanceIntakeRepository
{
    public async Task<GrievanceIntakeQueue> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = await InScope(scope).AsNoTracking()
            .OrderBy(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new IntakeSummary(item.Reference, item.Subject, item.Category, item.DepartmentId,
                item.Status, item.SubmittedAt)).ToArrayAsync(cancellationToken);
        var departments = await database.Query<Department>().AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new IntakeDepartment(department.Id, department.Name))
            .ToArrayAsync(cancellationToken);
        var categories = await ActiveCategories().OrderBy(category => category.Name)
            .Select(category => new GrievanceCategoryOption(category.Id, category.Name, category.DepartmentId)).ToArrayAsync(cancellationToken);
        return new(cases, departments, scope.OrganizationWide, categories);
    }

    public async Task<GrievanceIntakeDetail?> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var item = await FindCase(scope, reference).AsNoTracking()
            .Select(grievance => new
            {
                Summary = new IntakeSummary(grievance.Reference, grievance.Subject, grievance.Category, grievance.DepartmentId,
                    grievance.Status, grievance.SubmittedAt),
                grievance.Description,
                grievance.ClosureReason,
                AssignmentId = database.Query<GrievanceAssignment>().Where(a => a.GrievanceId == grievance.Id &&
                    a.Kind == GrievanceAssignmentKind.CaseOfficer && a.EndedAt == null).Select(a => (Guid?)a.Id).FirstOrDefault(),
                OfficerId = database.Query<GrievanceAssignment>().Where(a => a.GrievanceId == grievance.Id &&
                    a.Kind == GrievanceAssignmentKind.CaseOfficer && a.EndedAt == null).Select(a => (Guid?)a.AssigneeId).FirstOrDefault(),
                CategoryReviewed = database.Query<WorkflowAuditEvent>().Any(entry =>
                    entry.Workflow == "grievance" && entry.Reference == grievance.Reference &&
                    (entry.Action == "Grievance categorized" || entry.Action == "Category confirmed"))
            }).SingleOrDefaultAsync(cancellationToken);
        if (item is null) return null;

        var canCancel = item.Summary.Status is GrievanceStatus.Submitted or GrievanceStatus.Acknowledged or
            GrievanceStatus.Assigned or GrievanceStatus.Investigating;
        var officers = canCancel ? await EligibleOfficers(item.Summary.DepartmentId).Where(u => u.Id != item.OfficerId).AsNoTracking()
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Email)
            .Select(user => new IntakeOfficer(user.Id, user.DisplayName, user.Email)).ToArrayAsync(cancellationToken) : [];
        return new(item.Summary, item.Description, officers, item.CategoryReviewed, item.AssignmentId, canCancel,
            item.Summary.Status == GrievanceStatus.Cancelled ? item.ClosureReason : null);
    }

    public Task<int> AcknowledgeSubmittedAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        database.SetGrievanceStatusAsync(FindCase(scope, reference).Where(item => item.Status == GrievanceStatus.Submitted),
            GrievanceStatus.Acknowledged, cancellationToken);

    public Task<GrievanceStatus?> GetStatusAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        FindCase(scope, reference).Select(item => (GrievanceStatus?)item.Status).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> CaseExistsAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        FindCase(scope, reference).AnyAsync(cancellationToken);

    public Task<bool> DepartmentExistsAsync(Guid departmentId, CancellationToken cancellationToken) =>
        database.Query<Department>().AnyAsync(item => item.Id == departmentId, cancellationToken);

    public Task<GrievanceCategoryOption?> FindActiveCategoryAsync(string normalizedName, CancellationToken cancellationToken) =>
        ActiveCategories().Where(item => item.NormalizedName == normalizedName)
            .Select(item => new GrievanceCategoryOption(item.Id, item.Name, item.DepartmentId)).SingleOrDefaultAsync(cancellationToken);

    public Task<int> UpdatePendingCategoryAsync(RoleScope scope, string reference, GrievanceCategoryOption category, Guid? departmentId,
        string? previousCategory, Guid? previousDepartmentId, CancellationToken cancellationToken)
    {
        var currentCategory = ActiveCategories().Where(item => item.Id == category.Id && item.Name == category.Name && item.DepartmentId == category.DepartmentId);
        return database.CategorizeGrievancesAsync(Pending(FindCase(scope, reference)).Where(item =>
            item.DepartmentId == previousDepartmentId && item.Category == previousCategory && currentCategory.Any()),
            category.Name, departmentId, cancellationToken);
    }

    public Task<IntakeAssignmentCase?> FindCaseForAssignmentAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken) => FindCase(scope, reference)
        .Select(item => new IntakeAssignmentCase(item.Id, item.Status, item.DepartmentId)).SingleOrDefaultAsync(cancellationToken);

    public Task<IntakeAssignee?> FindEligibleAssigneeAsync(Guid officerId, Guid? departmentId,
        CancellationToken cancellationToken) => EligibleOfficers(departmentId).Where(user => user.Id == officerId)
        .Select(user => new IntakeAssignee(user.Id, user.DisplayName)).SingleOrDefaultAsync(cancellationToken);

    public Task<int> MarkAcknowledgedCaseAssignedAsync(RoleScope scope, string reference, Guid officerId, Guid? departmentId,
        CancellationToken cancellationToken)
    {
        var eligible = EligibleOfficers(departmentId).Where(user => user.Id == officerId);
        return database.SetGrievanceStatusAsync(FindCase(scope, reference).Where(item =>
                item.Status == GrievanceStatus.Acknowledged && item.DepartmentId == departmentId && eligible.Any() &&
                database.Query<WorkflowAuditEvent>().Any(entry => entry.Workflow == "grievance" &&
                    entry.Reference == item.Reference &&
                    (entry.Action == "Grievance categorized" || entry.Action == "Category confirmed"))),
            GrievanceStatus.Assigned, cancellationToken);
    }

    public void AddAssignment(GrievanceAssignment assignment) => database.Add(assignment);

    private IQueryable<GrievanceCategory> ActiveCategories() =>
        database.Query<GrievanceCategory>().AsNoTracking().Where(item => item.IsActive);

    private IQueryable<Grievance> InScope(RoleScope scope) =>
        database.Query<Grievance>().Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    public async Task<bool> CancelAsync(RoleScope scope, IntakeAssignmentCase item, string reason, CancellationToken cancellationToken)
    {
        if (item.Status is not (GrievanceStatus.Submitted or GrievanceStatus.Acknowledged or
            GrievanceStatus.Assigned or GrievanceStatus.Investigating))
            return false;
        var updated = await InScope(scope)
            .Where(grievance => grievance.Id == item.Id && grievance.DepartmentId == item.DepartmentId && grievance.Status == item.Status)
            .ExecuteUpdateAsync(set => set.SetProperty(grievance => grievance.Status, GrievanceStatus.Cancelled)
                .SetProperty(grievance => grievance.ClosureReason, reason), cancellationToken);
        if (updated != 1) return false;

        var endedAt = DateTimeOffset.UtcNow;
        await database.Query<GrievanceAssignment>().Where(assignment => assignment.GrievanceId == item.Id && assignment.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(assignment => assignment.EndedAt, endedAt), cancellationToken);
        return true;
    }

    public async Task<Guid?> ReplaceAsync(RoleScope scope, IntakeAssignmentCase item, Guid assignmentId,
        Guid officerId, CancellationToken token)
    {
        var eligible = EligibleOfficers(item.DepartmentId).Where(user => user.Id == officerId);
        var current = database.Query<GrievanceAssignment>().Where(a => a.Id == assignmentId &&
            a.GrievanceId == item.Id && a.Kind == GrievanceAssignmentKind.CaseOfficer &&
            a.EndedAt == null && a.AssigneeId != officerId);
        // Lock the case first, then compare-and-end exactly the assignment shown to intake.
        var locked = await database.SetGrievanceStatusAsync(InScope(scope).Where(g => g.Id == item.Id &&
            g.Status == item.Status && g.DepartmentId == item.DepartmentId && eligible.Any()), item.Status, token);
        if (locked != 1) return null;
        var previous = await current.Select(a => (Guid?)a.AssigneeId).SingleOrDefaultAsync(token);
        if (previous is null) return null;
        var ended = await current.ExecuteUpdateAsync(set => set.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow), token);
        return ended == 1 ? previous : null;
    }

    private static IQueryable<Grievance> Pending(IQueryable<Grievance> cases) =>
        cases.Where(item => item.Status == GrievanceStatus.Submitted || item.Status == GrievanceStatus.Acknowledged);

    private IQueryable<Grievance> FindCase(RoleScope scope, string reference)
    {
        var normalizedReference = reference.Trim().ToUpperInvariant();
        return InScope(scope).Where(item => item.Reference == normalizedReference);
    }

    private IQueryable<User> EligibleOfficers(Guid? departmentId) =>
        database.Query<User>().Where(user => user.IsActive && user.PasswordHash != null &&
            (from grant in database.Query<UserRole>()
             join role in database.Query<Role>() on grant.RoleId equals role.Id
             where grant.UserId == user.Id && role.Name == RoleNames.CaseOfficer &&
                 (grant.DepartmentId == null || grant.DepartmentId == departmentId)
             select grant.Id).Any());
}
