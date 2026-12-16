using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CGMS.API.Services.WorkflowResult;

namespace CGMS.API.Services;

public sealed class GrievanceIntakeService(CgmsDbContext database, WorkflowAuditService audit)
{
    private static IQueryable<Grievance> InScope(CgmsDbContext database, RoleScope scope) =>
        database.Grievances.Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    private static IQueryable<Grievance> Pending(IQueryable<Grievance> cases) =>
        cases.Where(item => item.Status == GrievanceStatus.Submitted || item.Status == GrievanceStatus.Acknowledged);

    private static IQueryable<Grievance> FindCase(CgmsDbContext database, RoleScope scope, string reference)
    {
        var normalizedReference = reference.Trim().ToUpperInvariant();
        return InScope(database, scope).Where(item => item.Reference == normalizedReference);
    }

    private static IQueryable<User> EligibleOfficers(CgmsDbContext database, Guid? departmentId) =>
        database.Users.Where(user => user.IsActive && user.PasswordHash != null &&
            (from grant in database.UserRoles
             join role in database.Roles on grant.RoleId equals role.Id
             where grant.UserId == user.Id && role.Name == RoleNames.CaseOfficer &&
                 (grant.DepartmentId == null || grant.DepartmentId == departmentId)
             select grant.Id).Any());

    internal async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = await Pending(InScope(database, scope)).AsNoTracking()
            .OrderBy(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new IntakeSummary(item.Reference, item.Subject, item.Category, item.DepartmentId,
                item.Status, item.SubmittedAt)).ToArrayAsync(cancellationToken);
        var departments = await database.Departments.AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);
        return Success(new { Cases = cases, Departments = departments, AllowsUnassigned = scope.OrganizationWide });
    }

    internal async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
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

    internal async Task<WorkflowResult> AcknowledgeAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var cases = FindCase(database, scope, reference);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var updated = await cases.Where(item => item.Status == GrievanceStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Acknowledged), cancellationToken);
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

    internal async Task<WorkflowResult> CategorizeAsync(RoleScope scope, string reference, CategorizeRequest request,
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
            if (!await database.Departments.AnyAsync(item => item.Id == departmentId, cancellationToken))
            {
                return Invalid("Choose a valid department.");
            }
        }
        else if (!scope.OrganizationWide)
        {
            return Denied();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await Pending(caseQuery)
                .Where(item => item.DepartmentId == request.PreviousDepartmentId && item.Category == request.PreviousCategory)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Category, category)
                    .SetProperty(item => item.DepartmentId, request.DepartmentId), cancellationToken);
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
        catch (PostgresException exception) when (exception is
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_Grievances_Departments_DepartmentId" })
        {
            return CaseChanged();
        }
    }

    internal async Task<WorkflowResult> AssignAsync(RoleScope scope, string reference, AssignRequest request,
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

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await caseQuery
                .Where(item => item.Status == GrievanceStatus.Acknowledged && item.DepartmentId == request.DepartmentId && eligible.Any())
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Assigned), cancellationToken);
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
            database.GrievanceAssignments.Add(assignment);
            audit.Grievance(scope, "Case officer assigned", reference,
                new("Case officer", officer.DisplayName), new("Officer ID", officer.Id.ToString()),
                new("Status", "Assigned", "Acknowledged"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { OfficerName = officer.DisplayName, Status = "Assigned" });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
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
