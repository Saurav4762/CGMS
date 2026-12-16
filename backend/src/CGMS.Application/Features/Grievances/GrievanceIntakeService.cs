using CGMS.Application.Features.Audit;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceIntakeService(IWorkflowStore database, WorkflowAuditService audit)
{
    private static IQueryable<Grievance> InScope(IWorkflowStore database, RoleScope scope) =>
        database.Query<Grievance>().Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    private static IQueryable<Grievance> Pending(IQueryable<Grievance> cases) =>
        cases.Where(item => item.Status == GrievanceStatus.Submitted || item.Status == GrievanceStatus.Acknowledged);

    private static IQueryable<Grievance> FindCase(IWorkflowStore database, RoleScope scope, string reference)
    {
        var normalizedReference = reference.Trim().ToUpperInvariant();
        return InScope(database, scope).Where(item => item.Reference == normalizedReference);
    }

    private static IQueryable<User> EligibleOfficers(IWorkflowStore database, Guid? departmentId) =>
        database.Query<User>().Where(user => user.IsActive && user.PasswordHash != null &&
            (from grant in database.Query<UserRole>()
             join role in database.Query<Role>() on grant.RoleId equals role.Id
             where grant.UserId == user.Id && role.Name == RoleNames.CaseOfficer &&
                 (grant.DepartmentId == null || grant.DepartmentId == departmentId)
             select grant.Id).Any());

    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = await Pending(InScope(database, scope)).AsNoTracking()
            .OrderBy(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new IntakeSummary(item.Reference, item.Subject, item.Category, item.DepartmentId,
                item.Status, item.SubmittedAt)).ToArrayAsync(cancellationToken);
        var departments = await database.Query<Department>().AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);
        return Success(new { Cases = cases, Departments = departments, AllowsUnassigned = scope.OrganizationWide });
    }

    public async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var item = await Pending(FindCase(database, scope, reference)).AsNoTracking()
            .Select(grievance => new
            {
                Summary = new IntakeSummary(grievance.Reference, grievance.Subject, grievance.Category, grievance.DepartmentId,
                    grievance.Status, grievance.SubmittedAt),
                grievance.Description
            }).SingleOrDefaultAsync(cancellationToken);
        if (item is null)
        {
            return CaseUnavailable();
        }

        var officers = await EligibleOfficers(database, item.Summary.DepartmentId).AsNoTracking()
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Email)
            .Select(user => new { user.Id, user.DisplayName, user.Email }).ToArrayAsync(cancellationToken);
        return Success(new { Case = item.Summary, item.Description, Officers = officers });
    }

    public async Task<WorkflowResult> AcknowledgeAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var cases = FindCase(database, scope, reference);
        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        var updated = await database.SetGrievanceStatusAsync(cases.Where(item => item.Status == GrievanceStatus.Submitted),
                GrievanceStatus.Acknowledged, cancellationToken);
        if (updated > 0)
        {
            audit.Grievance(scope, "Grievance acknowledged", reference,
                new WorkflowAuditService.Change("Status", "Acknowledged", "Submitted"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { Status = "Acknowledged" });
        }

        var current = await cases.Select(item => (GrievanceStatus?)item.Status).SingleOrDefaultAsync(cancellationToken);
        return current switch
        {
            null => CaseUnavailable(),
            GrievanceStatus.Acknowledged => Success(new { Status = "Acknowledged" }),
            _ => CaseChanged()
        };
    }

    public async Task<WorkflowResult> CategorizeAsync(RoleScope scope, string reference, CategorizeRequest request,
        CancellationToken cancellationToken)
    {
        var caseQuery = FindCase(database, scope, reference);
        if (!await caseQuery.AnyAsync(cancellationToken))
        {
            return CaseUnavailable();
        }

        var category = request.Category?.Trim();
        if (string.IsNullOrEmpty(category) || category.Length > 100 || category.Contains('\0'))
        {
            return Invalid("Enter a category of 1 to 100 characters.");
        }

        if (request.DepartmentId is Guid departmentId)
        {
            if (!scope.Includes(departmentId)) return Denied();
            if (!await database.Query<Department>().AnyAsync(item => item.Id == departmentId, cancellationToken))
            {
                return Invalid("Choose a valid department.");
            }
        }
        else if (!scope.OrganizationWide)
        {
            return Denied();
        }

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await database.CategorizeGrievancesAsync(Pending(caseQuery)
                .Where(item => item.DepartmentId == request.PreviousDepartmentId && item.Category == request.PreviousCategory), category, request.DepartmentId, cancellationToken);
            if (updated == 0) return CaseChanged();

            List<WorkflowAuditService.Change> changes = [];
            if (request.PreviousCategory != category)
                changes.Add(new("Category", category, request.PreviousCategory));
            if (request.PreviousDepartmentId != request.DepartmentId)
                changes.Add(new("Department ID", request.DepartmentId?.ToString() ?? "Unassigned",
                    request.PreviousDepartmentId?.ToString() ?? "Unassigned"));
            if (changes.Count > 0)
            {
                audit.Grievance(scope, "Grievance categorized", reference, [.. changes]);
                await database.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            return Success(new { Category = category, request.DepartmentId });
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.GrievanceDepartment })
        {
            return CaseChanged();
        }
    }

    public async Task<WorkflowResult> AssignAsync(RoleScope scope, string reference, AssignRequest request,
        CancellationToken cancellationToken)
    {
        var caseQuery = FindCase(database, scope, reference);
        var selected = await caseQuery.Select(item => new { item.Id, item.Status, item.DepartmentId })
            .SingleOrDefaultAsync(cancellationToken);
        if (selected is null)
        {
            return CaseUnavailable();
        }

        if (selected.Status != GrievanceStatus.Acknowledged || selected.DepartmentId != request.DepartmentId)
        {
            return CaseChanged();
        }

        var eligible = EligibleOfficers(database, selected.DepartmentId).Where(user => user.Id == request.OfficerId);
        var officer = await eligible.Select(user => new { user.Id, user.DisplayName }).SingleOrDefaultAsync(cancellationToken);
        if (officer is null)
        {
            return Invalid("Choose an active Case Officer with access to this department.");
        }

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await database.SetGrievanceStatusAsync(caseQuery.Where(item =>
                    item.Status == GrievanceStatus.Acknowledged && item.DepartmentId == request.DepartmentId && eligible.Any()),
                GrievanceStatus.Assigned, cancellationToken);
            if (updated == 0)
            {
                return CaseChanged();
            }

            var assignment = new GrievanceAssignment
            {
                GrievanceId = selected.Id,
                AssigneeId = officer.Id,
                AssignedById = scope.UserId,
                Kind = GrievanceAssignmentKind.CaseOfficer
            };
            database.Add(assignment);
            audit.Grievance(scope, "Case officer assigned", reference,
                new("Case officer", officer.DisplayName), new("Officer ID", officer.Id.ToString()),
                new("Status", "Assigned", "Acknowledged"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { OfficerName = officer.DisplayName, Status = "Assigned" });
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate or PersistenceError.MissingReference })
        {
            return CaseChanged();
        }
    }

    private WorkflowResult CaseUnavailable() =>
        Missing("This case is unavailable in your intake queue.");

    private WorkflowResult CaseChanged() =>
        Conflict("The case or officer changed. Refresh the queue and try again.");

    private sealed record IntakeSummary(string Reference, string Subject, string? Category, Guid? DepartmentId,
        [property: JsonConverter(typeof(JsonStringEnumConverter<GrievanceStatus>))] GrievanceStatus Status,
        DateTimeOffset SubmittedAt);
    public sealed record CategorizeRequest(string? Category, [property: JsonRequired] Guid? DepartmentId,
        [property: JsonRequired] Guid? PreviousDepartmentId, [property: JsonRequired] string? PreviousCategory);
    public sealed record AssignRequest(Guid OfficerId, [property: JsonRequired] Guid? DepartmentId);
}
