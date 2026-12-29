using CGMS.Application.Features.Audit;
using System.Security.Cryptography;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceSubmissionService(IWorkflowStore database, WorkflowAuditService audit)
{
    internal static IQueryable<Grievance> OwnCases(IWorkflowStore database, Guid filerId, bool isRosterStudent) =>
        database.Query<Grievance>().AsNoTracking().Where(grievance => isRosterStudent
            ? grievance.StudentRosterEntryId == filerId : grievance.FilerId == filerId);

    public async Task<WorkflowResult> GetCasesAsync(RoleScope scope, CancellationToken cancellationToken, bool isRosterStudent = false)
    {
        var cases = await OwnCases(database, scope.UserId, isRosterStudent).OrderByDescending(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new CaseSummary(item.Reference, item.Subject, PublicStatus(item.Status), item.SubmittedAt))
            .ToArrayAsync(cancellationToken);
        var departments = await database.Query<Department>().AsNoTracking()
            .Where(department => isRosterStudent || scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);
        var categories = await database.Query<GrievanceCategory>().AsNoTracking()
            .Where(item => item.IsActive).OrderBy(item => item.Name)
            .Select(item => new { item.Name, Department = database.Query<Department>()
                .Where(unit => unit.Id == item.DepartmentId).Select(unit => unit.Name).FirstOrDefault() })
            .ToArrayAsync(cancellationToken);
        return Success(new { Cases = cases, Categories = categories.Select(item => item.Name), CategoryRoutes = categories, Departments = departments, AllowsUnassigned = scope.OrganizationWide });
    }

    public async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken, bool isRosterStudent = false)
    {
        var filerId = scope.UserId;
        var normalized = reference.Trim().ToUpperInvariant();
        var item = await ReadDetailsAsync(database, OwnCases(database, filerId, isRosterStudent).Where(grievance => grievance.Reference == normalized),
            cancellationToken);
        return item is null ? Missing("Case reference not found.") : Success(item);
    }

    public async Task<WorkflowResult> SubmitAsync(RoleScope scope, SubmitRequest request,
        CancellationToken cancellationToken, bool isRosterStudent = false)
    {
        if (request.SubmissionId == Guid.Empty)
        {
            return Invalid("A submission ID is required.");
        }

        var caseId = SubmissionCaseId(scope.UserId, request.SubmissionId);
        var priorSubmission = OwnCases(database, scope.UserId, isRosterStudent).Where(item => item.Id == caseId);
        var existing = await ReadDetailsAsync(database, priorSubmission, cancellationToken);
        if (existing is not null)
        {
            return Success(existing);
        }

        var subject = request.Subject?.Trim();
        var description = request.Description?.Trim();
        var category = request.Category?.Trim();
        if (string.IsNullOrEmpty(subject) || subject.Length > 250 || subject.Contains('\0'))
        {
            return Invalid("Enter a subject of 1 to 250 characters.");
        }

        if (string.IsNullOrEmpty(description) || description.Length > 5_000 || description.Contains('\0'))
        {
            return Invalid("Enter a description of 1 to 5,000 characters.");
        }

        if (category?.Length > 100 || category?.Contains('\0') == true)
        {
            return Invalid("Use 100 characters or fewer for the category.");
        }

        Guid? destination = null;
        if (!string.IsNullOrEmpty(category))
        {
            var normalized = GrievanceCategory.NormalizeName(category);
            var route = await database.Query<GrievanceCategory>().AsNoTracking()
                .Where(item => item.IsActive && item.NormalizedName == normalized)
                .Select(item => new { item.Name, item.DepartmentId }).SingleOrDefaultAsync(cancellationToken);
            if (route is null) return Invalid("Choose an active category or leave it for intake.");
            category = route.Name;
            destination = route.DepartmentId;
        }

        if (destination is null && request.DepartmentId is Guid departmentId)
        {
            if (!isRosterStudent && !scope.Includes(departmentId))
            {
                return Denied();
            }

            if (!await database.Query<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken))
            {
                return Invalid("Choose a valid department.");
            }
        }
        else if (destination is null && !scope.OrganizationWide)
        {
            return Invalid(isRosterStudent ? "Choose a department for this grievance." :
                "Choose a department from your filer role grants.");
        }

        var grievance = new Grievance
        {
            Id = caseId,
            FilerId = isRosterStudent ? null : scope.UserId,
            StudentRosterEntryId = isRosterStudent ? scope.UserId : null,
            DepartmentId = destination ?? request.DepartmentId,
            Reference = NewReference(),
            Subject = subject,
            Description = description,
            Category = string.IsNullOrEmpty(category) ? null : category
        };
        database.Add(grievance);
        List<WorkflowAuditService.Change> changes =
        [
            new("Status", "Submitted"), new("Department ID", grievance.DepartmentId?.ToString() ?? "Unassigned")
        ];
        if (grievance.Category is not null) changes.Add(new("Category", grievance.Category));
        var auditEvent = audit.Grievance(scope, "Grievance submitted", grievance.Reference, [.. changes]);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                var receipt = new CaseDetails(grievance.Reference, grievance.Subject, grievance.Description,
                    grievance.Category, PublicStatus(grievance.Status), grievance.SubmittedAt, grievance.ClosedAt, null, null);
                return Created(receipt, grievance.Reference);
            }
            catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.GrievanceReference })
            {
                grievance.Reference = NewReference();
                auditEvent.Reference = grievance.Reference;
            }
            catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.GrievanceSubmission })
            {
                existing = await ReadDetailsAsync(database, priorSubmission, cancellationToken);
                return existing is null
                    ? Conflict("Couldn’t save this grievance. Start a new submission and try again.")
                    : Success(existing);
            }
            catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.GrievanceDepartment })
            {
                return Conflict("The department changed. Refresh and try again.");
            }
        }

        return Retry("Couldn’t allocate a case reference. Try again.");
    }

    private static Task<CaseDetails?> ReadDetailsAsync(IWorkflowStore database, IQueryable<Grievance> query,
        CancellationToken cancellationToken) =>
        query.Select(item => new CaseDetails(item.Reference, item.Subject, item.Description,
            item.Category, PublicStatus(item.Status), item.SubmittedAt, item.ClosedAt,
            item.Status == GrievanceStatus.Cancelled ? item.ClosureReason : null,
            database.Query<GrievanceOutcomePublication>().Where(publication => publication.GrievanceId == item.Id)
                .Select(publication => new SharedOutcome(publication.Message, publication.SharedAt)).FirstOrDefault()))
            .SingleOrDefaultAsync(cancellationToken);

    private static string NewReference()
    {
        var value = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        return $"GRV-{value[..8]}-{value[8..]}";
    }

    private static Guid SubmissionCaseId(Guid filerId, Guid submissionId)
    {
        Span<byte> input = stackalloc byte[32];
        filerId.TryWriteBytes(input);
        submissionId.TryWriteBytes(input[16..]);
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(input, digest);
        return new Guid(digest[..16]);
    }

    private static string PublicStatus(GrievanceStatus status) => status switch
    {
        GrievanceStatus.Submitted => "Submitted",
        GrievanceStatus.Acknowledged => "Acknowledged",
        GrievanceStatus.Resolved => "Resolved",
        GrievanceStatus.Closed => "Closed",
        GrievanceStatus.Cancelled => "Cancelled",
        _ => "Under review"
    };

    public sealed record SubmitRequest(Guid SubmissionId, string? Subject, string? Description, string? Category,
        Guid? DepartmentId);
    private sealed record CaseSummary(string Reference, string Subject, string Status, DateTimeOffset SubmittedAt);
    private sealed record CaseDetails(string Reference, string Subject, string Description, string? Category, string Status,
        DateTimeOffset SubmittedAt, DateTimeOffset? ClosedAt, string? CancellationReason, SharedOutcome? Outcome);
}
