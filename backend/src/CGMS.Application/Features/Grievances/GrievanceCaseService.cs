using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Deadlines;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceCaseService(IWorkflowStore database, WorkflowAuditService audit, WorkflowDeadlineService deadlines)
{
    internal static IQueryable<Grievance> AssignedCases(IWorkflowStore database, RoleScope scope) =>
        database.Query<Grievance>().Where(item =>
            (scope.OrganizationWide || (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value))) &&
            database.Query<GrievanceAssignment>().Any(assignment => assignment.GrievanceId == item.Id &&
                assignment.AssigneeId == scope.UserId && assignment.Kind == GrievanceAssignmentKind.CaseOfficer &&
                assignment.EndedAt == null));

    private static IQueryable<Grievance> FindCase(IWorkflowStore database, RoleScope scope, string reference)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        return AssignedCases(database, scope).Where(item => item.Reference == normalized);
    }

    private static IQueryable<CaseSummary> ReadSummaries(IWorkflowStore database, IQueryable<Grievance> cases) =>
        from item in cases
        join department in database.Query<Department>() on item.DepartmentId equals department.Id into departments
        from department in departments.DefaultIfEmpty()
        orderby item.SubmittedAt, item.Reference
        select new CaseSummary(item.Reference, item.Subject, item.Category,
            department == null ? null : department.Name, item.Status, item.SubmittedAt);

    public async Task<WorkflowResult> GetCasesAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = AssignedCases(database, scope).AsNoTracking();
        return Success(await ReadSummaries(database, cases).ToArrayAsync(cancellationToken));
    }

    public async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var cases = FindCase(database, scope, reference).AsNoTracking();
        var summary = await ReadSummaries(database, cases).SingleOrDefaultAsync(cancellationToken);
        if (summary is null) return Unavailable();

        var description = await cases.Select(item => item.Description).SingleOrDefaultAsync(cancellationToken);
        if (description is null) return Unavailable();

        var caseIds = cases.Select(item => item.Id);
        var notes = await (from note in database.Query<GrievanceInvestigationNote>().AsNoTracking()
                           join author in database.Query<User>() on note.AuthorId equals author.Id
                           where caseIds.Contains(note.GrievanceId)
                           orderby note.CreatedAt descending, note.Id descending
                           select new { note.Id, note.Text, note.CreatedAt, Author = author.DisplayName })
            .ToArrayAsync(cancellationToken);
        var proposals = await (from proposal in database.Query<GrievanceOutcomeProposal>().AsNoTracking()
                               join author in database.Query<User>() on proposal.ProposedById equals author.Id
                               where caseIds.Contains(proposal.GrievanceId)
                               orderby proposal.SubmittedAt descending, proposal.Id descending
                               select new { proposal.Id, proposal.Text, proposal.SubmittedAt, Author = author.DisplayName })
            .ToArrayAsync(cancellationToken);
        var reviews = await (from review in database.Query<GrievanceOutcomeReview>().AsNoTracking()
                             join proposal in database.Query<GrievanceOutcomeProposal>() on review.ProposalId equals proposal.Id
                             join reviewer in database.Query<User>() on review.ReviewerId equals reviewer.Id
                             where caseIds.Contains(proposal.GrievanceId)
                             select new { review.ProposalId, review.Approved, review.Feedback, review.ReviewedAt,
                                 Reviewer = reviewer.DisplayName }).ToArrayAsync(cancellationToken);
        var targets = await deadlines.GetGrievanceTargetsAsync(summary.SubmittedAt, cancellationToken);
        return Success(new { Case = summary, Description = description, Notes = notes, Proposals = proposals, Reviews = reviews, Targets = targets });
    }

    public Task<WorkflowResult> AddNoteAsync(RoleScope scope, string reference, CaseText request,
        CancellationToken cancellationToken) =>
        RecordAsync(reference, request, scope, GrievanceStatus.Investigating, cancellationToken);

    public Task<WorkflowResult> ProposeOutcomeAsync(RoleScope scope, string reference, CaseText request,
        CancellationToken cancellationToken) =>
        RecordAsync(reference, request, scope, GrievanceStatus.AwaitingReview, cancellationToken);

    private async Task<WorkflowResult> RecordAsync(string reference, CaseText request, RoleScope scope,
        GrievanceStatus status, CancellationToken cancellationToken)
    {
        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 4000 || text.Contains('\0'))
            return Invalid("Enter text of 1 to 4,000 characters.");

        var cases = FindCase(database, scope, reference);
        var caseId = await cases.Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (caseId is null) return Unavailable();

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        var updated = await database.SetGrievanceStatusAsync(cases.Where(item => item.Id == caseId &&
                (item.Status == GrievanceStatus.Assigned || item.Status == GrievanceStatus.Investigating)),
                status, cancellationToken);
        // A waiting UPDATE can see an old assignment snapshot. Re-read after acquiring
        // the case lock so a committed handover invalidates this write before it is saved.
        if (updated == 0 || !await cases.AnyAsync(item => item.Id == caseId, cancellationToken))
        {
            return Conflict("This case changed or has been submitted for review. Refresh and try again.");
        }

        var now = DateTimeOffset.UtcNow;
        if (status == GrievanceStatus.Investigating)
        {
            database.Add(new GrievanceInvestigationNote
            {
                GrievanceId = caseId.Value, AuthorId = scope.UserId, Text = text, CreatedAt = now
            });
        }
        else
        {
            database.Add(new GrievanceOutcomeProposal
            {
                GrievanceId = caseId.Value, ProposedById = scope.UserId, Text = text, SubmittedAt = now
            });
        }

        var noteAdded = status == GrievanceStatus.Investigating;
        audit.Grievance(scope, noteAdded ? "Investigation note added" : "Outcome proposed", reference,
            new WorkflowAuditService.Change("Status", noteAdded ? "Investigating" : "Awaiting review"));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Success(new { Status = status.ToString() });
    }

    private WorkflowResult Unavailable() =>
        Missing("This case is unavailable in your assignments.");

    public sealed record CaseText(string? Text);
    private sealed record CaseSummary(string Reference, string Subject, string? Category, string? Department,
        [property: JsonConverter(typeof(JsonStringEnumConverter<GrievanceStatus>))] GrievanceStatus Status,
        DateTimeOffset SubmittedAt);
}
