using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-intake")]
[Authorize]
[RequireRoleScope(RoleNames.GrievanceIntakeOfficer)]
public sealed class GrievanceIntakeController(CgmsDbContext database) : ControllerBase
{
    private static IQueryable<Grievance> InScope(CgmsDbContext database, RoleScope scope) =>
        database.Grievances.Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    private static IQueryable<Grievance> Pending(IQueryable<Grievance> cases) =>
        cases.Where(item => item.Status == GrievanceStatus.Submitted || item.Status == GrievanceStatus.Acknowledged);

    private static IQueryable<Grievance> FindCase(CgmsDbContext database, HttpContext context, string reference)
    {
        var normalizedReference = reference.Trim().ToUpperInvariant();
        return InScope(database, context.Features.Get<RoleScope>()!).Where(item => item.Reference == normalizedReference);
    }

    private static IQueryable<User> EligibleOfficers(CgmsDbContext database, Guid? departmentId) =>
        database.Users.Where(user => user.IsActive && user.PasswordHash != null &&
            (from grant in database.UserRoles
             join role in database.Roles on grant.RoleId equals role.Id
             where grant.UserId == user.Id && role.Name == RoleNames.CaseOfficer &&
                 (grant.DepartmentId == null || grant.DepartmentId == departmentId)
             select grant.Id).Any());

    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken)
    {
        var scope = HttpContext.Features.Get<RoleScope>()!;
        var cases = await Pending(InScope(database, scope)).AsNoTracking()
            .OrderBy(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new IntakeSummary(item.Reference, item.Subject, item.Category, item.DepartmentId,
                item.Status, item.SubmittedAt)).ToArrayAsync(cancellationToken);
        var departments = await database.Departments.AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);
        return Ok(new { Cases = cases, Departments = departments, AllowsUnassigned = scope.OrganizationWide });
    }

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken)
    {
        var item = await Pending(FindCase(database, HttpContext, reference)).AsNoTracking()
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
        return Ok(new { Case = item.Summary, item.Description, Officers = officers });
    }

    [HttpPost("{reference}/acknowledge")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AcknowledgeAsync(string reference, CancellationToken cancellationToken)
    {
        var cases = FindCase(database, HttpContext, reference);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var updated = await cases.Where(item => item.Status == GrievanceStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Acknowledged), cancellationToken);
        if (updated > 0)
        {
            WorkflowAudit.Grievance(database, HttpContext, "Grievance acknowledged", reference,
                new WorkflowAudit.Change("Status", "Acknowledged", "Submitted"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { Status = "Acknowledged" });
        }

        var current = await cases.Select(item => (GrievanceStatus?)item.Status).SingleOrDefaultAsync(cancellationToken);
        return current switch
        {
            null => CaseUnavailable(),
            GrievanceStatus.Acknowledged => Ok(new { Status = "Acknowledged" }),
            _ => CaseChanged()
        };
    }

    [HttpPut("{reference}/category")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CategorizeAsync(string reference, CategorizeRequest request,
        CancellationToken cancellationToken)
    {
        var scope = HttpContext.Features.Get<RoleScope>()!;
        var caseQuery = FindCase(database, HttpContext, reference);
        if (!await caseQuery.AnyAsync(cancellationToken))
        {
            return CaseUnavailable();
        }

        var category = request.Category?.Trim();
        if (string.IsNullOrEmpty(category) || category.Length > 100 || category.Contains('\0'))
        {
            return BadRequest(new { Error = "Enter a category of 1 to 100 characters." });
        }

        if (request.DepartmentId is Guid departmentId)
        {
            if (!scope.Includes(departmentId)) return Forbid();
            if (!await database.Departments.AnyAsync(item => item.Id == departmentId, cancellationToken))
            {
                return BadRequest(new { Error = "Choose a valid department." });
            }
        }
        else if (!scope.OrganizationWide)
        {
            return Forbid();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await Pending(caseQuery)
                .Where(item => item.DepartmentId == request.PreviousDepartmentId && item.Category == request.PreviousCategory)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Category, category)
                    .SetProperty(item => item.DepartmentId, request.DepartmentId), cancellationToken);
            if (updated == 0) return CaseChanged();

            List<WorkflowAudit.Change> changes = [];
            if (request.PreviousCategory != category)
                changes.Add(new("Category", category, request.PreviousCategory));
            if (request.PreviousDepartmentId != request.DepartmentId)
                changes.Add(new("Department ID", request.DepartmentId?.ToString() ?? "Unassigned",
                    request.PreviousDepartmentId?.ToString() ?? "Unassigned"));
            if (changes.Count > 0)
            {
                WorkflowAudit.Grievance(database, HttpContext, "Grievance categorized", reference, [.. changes]);
                await database.SaveChangesAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { Category = category, request.DepartmentId });
        }
        catch (PostgresException exception) when (exception is
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_Grievances_Departments_DepartmentId" })
        {
            return CaseChanged();
        }
    }

    [HttpPost("{reference}/assignment")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AssignAsync(string reference, AssignRequest request,
        CancellationToken cancellationToken)
    {
        var caseQuery = FindCase(database, HttpContext, reference);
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
            return BadRequest(new { Error = "Choose an active Case Officer with access to this department." });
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
                AssignedById = HttpContext.Features.Get<RoleScope>()!.UserId,
                Kind = GrievanceAssignmentKind.CaseOfficer
            };
            database.GrievanceAssignments.Add(assignment);
            WorkflowAudit.Grievance(database, HttpContext, "Case officer assigned", reference,
                new("Case officer", officer.DisplayName), new("Officer ID", officer.Id.ToString()),
                new("Status", "Assigned", "Acknowledged"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { OfficerName = officer.DisplayName, Status = "Assigned" });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
        {
            return CaseChanged();
        }
    }

    private IActionResult CaseUnavailable() =>
        NotFound(new { Error = "This case is unavailable in your intake queue." });

    private IActionResult CaseChanged() =>
        Conflict(new { Error = "The case or officer changed. Refresh the queue and try again." });

    private sealed record IntakeSummary(string Reference, string Subject, string? Category, Guid? DepartmentId,
        [property: JsonConverter(typeof(JsonStringEnumConverter<GrievanceStatus>))] GrievanceStatus Status,
        DateTimeOffset SubmittedAt);
    public sealed record CategorizeRequest(string? Category, [property: JsonRequired] Guid? DepartmentId,
        [property: JsonRequired] Guid? PreviousDepartmentId, [property: JsonRequired] string? PreviousCategory);
    public sealed record AssignRequest(Guid OfficerId, [property: JsonRequired] Guid? DepartmentId);
}
