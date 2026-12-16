using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-cases")]
[Authorize]
[RequireRoleScope(RoleNames.CaseOfficer)]
public sealed class GrievanceCasesController(CgmsDbContext database) : ControllerBase
{
    private static IQueryable<Grievance> AssignedCases(CgmsDbContext database, RoleScope scope) =>
        database.Grievances.Where(item =>
            (scope.OrganizationWide || (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value))) &&
            database.GrievanceAssignments.Any(assignment => assignment.GrievanceId == item.Id &&
                assignment.AssigneeId == scope.UserId && assignment.Kind == GrievanceAssignmentKind.CaseOfficer &&
                assignment.EndedAt == null));

    private static IQueryable<Grievance> FindCase(CgmsDbContext database, RoleScope scope, string reference)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        return AssignedCases(database, scope).Where(item => item.Reference == normalized);
    }

    private static IQueryable<CaseSummary> ReadSummaries(CgmsDbContext database, IQueryable<Grievance> cases) =>
        from item in cases
        join department in database.Departments on item.DepartmentId equals department.Id into departments
        from department in departments.DefaultIfEmpty()
        orderby item.SubmittedAt, item.Reference
        select new CaseSummary(item.Reference, item.Subject, item.Category,
            department == null ? null : department.Name, item.Status, item.SubmittedAt);

    [HttpGet]
    public async Task<IActionResult> GetCasesAsync(CancellationToken cancellationToken)
    {
        var cases = AssignedCases(database, HttpContext.Features.Get<RoleScope>()!).AsNoTracking();
        return Ok(await ReadSummaries(database, cases).ToArrayAsync(cancellationToken));
    }

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken)
    {
        var cases = FindCase(database, HttpContext.Features.Get<RoleScope>()!, reference).AsNoTracking();
        var summary = await ReadSummaries(database, cases).SingleOrDefaultAsync(cancellationToken);
        if (summary is null) return Unavailable();

        var description = await cases.Select(item => item.Description).SingleOrDefaultAsync(cancellationToken);
        if (description is null) return Unavailable();

        var caseIds = cases.Select(item => item.Id);
        var notes = await (from note in database.GrievanceInvestigationNotes.AsNoTracking()
                           join author in database.Users on note.AuthorId equals author.Id
                           where caseIds.Contains(note.GrievanceId)
                           orderby note.CreatedAt descending, note.Id descending
                           select new { note.Id, note.Text, note.CreatedAt, Author = author.DisplayName })
            .ToArrayAsync(cancellationToken);
        var proposals = await (from proposal in database.GrievanceOutcomeProposals.AsNoTracking()
                               join author in database.Users on proposal.ProposedById equals author.Id
                               where caseIds.Contains(proposal.GrievanceId)
                               orderby proposal.SubmittedAt descending, proposal.Id descending
                               select new { proposal.Id, proposal.Text, proposal.SubmittedAt, Author = author.DisplayName })
            .ToArrayAsync(cancellationToken);
        var reviews = await (from review in database.GrievanceOutcomeReviews.AsNoTracking()
                             join proposal in database.GrievanceOutcomeProposals on review.ProposalId equals proposal.Id
                             join reviewer in database.Users on review.ReviewerId equals reviewer.Id
                             where caseIds.Contains(proposal.GrievanceId)
                             select new { review.ProposalId, review.Approved, review.Feedback, review.ReviewedAt,
                                 Reviewer = reviewer.DisplayName }).ToArrayAsync(cancellationToken);
        return Ok(new { Case = summary, Description = description, Notes = notes, Proposals = proposals, Reviews = reviews });
    }

    [HttpPost("{reference}/notes")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public Task<IActionResult> AddNoteAsync(string reference, CaseText request,
        CancellationToken cancellationToken) =>
        RecordAsync(reference, request, HttpContext, database, GrievanceStatus.Investigating, cancellationToken);

    [HttpPost("{reference}/outcomes")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public Task<IActionResult> ProposeOutcomeAsync(string reference, CaseText request,
        CancellationToken cancellationToken) =>
        RecordAsync(reference, request, HttpContext, database, GrievanceStatus.AwaitingReview, cancellationToken);

    private async Task<IActionResult> RecordAsync(string reference, CaseText request, HttpContext context,
        CgmsDbContext database, GrievanceStatus status, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 4000 || text.Contains('\0'))
            return BadRequest(new { Error = "Enter text of 1 to 4,000 characters." });

        var scope = context.Features.Get<RoleScope>()!;
        var cases = FindCase(database, scope, reference);
        var caseId = await cases.Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (caseId is null) return Unavailable();

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var updated = await cases.Where(item => item.Id == caseId &&
                (item.Status == GrievanceStatus.Assigned || item.Status == GrievanceStatus.Investigating))
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, status), cancellationToken);
        if (updated == 0)
        {
            return Conflict(new { Error = "This case changed or has been submitted for review. Refresh and try again." });
        }

        var now = DateTimeOffset.UtcNow;
        if (status == GrievanceStatus.Investigating)
        {
            database.GrievanceInvestigationNotes.Add(new GrievanceInvestigationNote
            {
                GrievanceId = caseId.Value, AuthorId = scope.UserId, Text = text, CreatedAt = now
            });
        }
        else
        {
            database.GrievanceOutcomeProposals.Add(new GrievanceOutcomeProposal
            {
                GrievanceId = caseId.Value, ProposedById = scope.UserId, Text = text, SubmittedAt = now
            });
        }

        var noteAdded = status == GrievanceStatus.Investigating;
        WorkflowAudit.Grievance(database, context, noteAdded ? "Investigation note added" : "Outcome proposed", reference,
            new WorkflowAudit.Change("Status", noteAdded ? "Investigating" : "Awaiting review"));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(new { Status = status.ToString() });
    }

    private IActionResult Unavailable() =>
        NotFound(new { Error = "This case is unavailable in your assignments." });

    public sealed record CaseText(string? Text);
    private sealed record CaseSummary(string Reference, string Subject, string? Category, string? Department,
        [property: JsonConverter(typeof(JsonStringEnumConverter<GrievanceStatus>))] GrievanceStatus Status,
        DateTimeOffset SubmittedAt);
}
