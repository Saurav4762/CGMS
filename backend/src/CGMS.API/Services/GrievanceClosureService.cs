using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CGMS.API.Services.WorkflowResult;

namespace CGMS.API.Services;

public sealed class GrievanceClosureService(CgmsDbContext database, WorkflowAuditService audit)
{
    private static IQueryable<Grievance> FindCase(CgmsDbContext database, RoleScope scope, string reference)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        return GrievanceReviewService.InScope(database, scope).Where(item => item.Reference == normalized);
    }

    private static IQueryable<ApprovedOutcome> Approved(CgmsDbContext database, IQueryable<Grievance> cases) =>
        from item in cases
        where item.Status == GrievanceStatus.Resolved
        from proposal in database.GrievanceOutcomeProposals.Where(proposal => proposal.GrievanceId == item.Id)
            .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id).Take(1)
        join review in database.GrievanceOutcomeReviews on proposal.Id equals review.ProposalId
        where review.Approved
        select new ApprovedOutcome { Case = item, Proposal = proposal, Review = review };

    internal async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = GrievanceReviewService.InScope(database, scope).AsNoTracking();
        var queue = from approved in Approved(database, cases)
                    join department in database.Departments on approved.Case.DepartmentId equals department.Id into departments
                    from department in departments.DefaultIfEmpty()
                    orderby approved.Review.ReviewedAt, approved.Case.Reference
                    select new
                    {
                        approved.Case.Reference, approved.Case.Subject,
                        Department = department == null ? null : department.Name,
                        ApprovedAt = approved.Review.ReviewedAt,
                        Shared = database.GrievanceOutcomePublications.Any(item => item.GrievanceId == approved.Case.Id)
                    };
        return Success(await queue.ToArrayAsync(cancellationToken));
    }

    internal async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var cases = FindCase(database, scope, reference).AsNoTracking();
        var query = from approved in Approved(database, cases)
                    join department in database.Departments on approved.Case.DepartmentId equals department.Id into departments
                    from department in departments.DefaultIfEmpty()
                    join publication in database.GrievanceOutcomePublications
                        on approved.Case.Id equals publication.GrievanceId into publications
                    from publication in publications.DefaultIfEmpty()
                    select new
                    {
                        approved.Case.Reference, approved.Case.Subject, approved.Case.Category,
                        Department = department == null ? null : department.Name,
                        ReviewId = approved.Review.Id, ApprovedAt = approved.Review.ReviewedAt,
                        ApprovedProposal = approved.Proposal.Text,
                        Publication = publication == null ? null : new SharedOutcome(publication.Message, publication.SharedAt)
                    };
        var result = await query.SingleOrDefaultAsync(cancellationToken);
        return result is null ? Unavailable() : Success(result);
    }

    internal async Task<WorkflowResult> ShareAsync(RoleScope scope, string reference, ShareRequest request,
        CancellationToken cancellationToken)
    {
        var message = request.Message?.Trim();
        if (request.ReviewId == Guid.Empty || string.IsNullOrEmpty(message) || message.Length > 4000 || message.Contains('\0'))
            return Invalid("Enter a filer-facing outcome of 1 to 4,000 characters.");

        var cases = FindCase(database, scope, reference);
        var caseId = await cases.Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (caseId is null) return Unavailable();

        var approved = Approved(database, cases).Where(item => item.Review.Id == request.ReviewId);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await cases.Where(item => item.Status == GrievanceStatus.Resolved &&
                    approved.Any(outcome => outcome.Case.Id == item.Id) &&
                    !database.GrievanceOutcomePublications.Any(publication => publication.GrievanceId == item.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Resolved), cancellationToken);
            if (updated == 0) return Changed();

            var sharedAt = DateTimeOffset.UtcNow;
            database.GrievanceOutcomePublications.Add(new GrievanceOutcomePublication
            {
                GrievanceId = caseId.Value, ReviewId = request.ReviewId,
                SharedById = scope.UserId, Message = message, SharedAt = sharedAt
            });
            audit.Grievance(scope, "Outcome shared", reference,
                new WorkflowAuditService.Change("Publication", "Shared with filer"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new SharedOutcome(message, sharedAt));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_GrievanceOutcomePublications" })
        {
            return Changed();
        }
    }

    internal async Task<WorkflowResult> CloseAsync(RoleScope scope, string reference, CloseRequest request,
        CancellationToken cancellationToken)
    {
        var cases = FindCase(database, scope, reference);
        var caseId = await cases.Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (caseId is null) return Unavailable();

        var approved = Approved(database, cases).Where(item => item.Review.Id == request.ReviewId);
        var publication = database.GrievanceOutcomePublications
            .Where(item => item.GrievanceId == caseId && item.ReviewId == request.ReviewId && item.ClosedById == null);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var closedAt = DateTimeOffset.UtcNow;
        var updated = await cases.Where(item => item.Status == GrievanceStatus.Resolved &&
                approved.Any(outcome => outcome.Case.Id == item.Id) && publication.Any())
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Closed)
                .SetProperty(item => item.ClosedAt, closedAt), cancellationToken);
        if (updated == 0) return Changed();

        var recorded = await publication.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ClosedById, scope.UserId),
            cancellationToken);
        if (recorded == 0) return Changed();

        audit.Grievance(scope, "Grievance closed", reference,
            new WorkflowAuditService.Change("Status", "Closed", "Resolved"));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Success(new { Status = "Closed", ClosedAt = closedAt });
    }

    private WorkflowResult Unavailable() =>
        Missing("This grievance is unavailable for closure.");

    private WorkflowResult Changed() =>
        Conflict("Share the current approved outcome before closing. If the case has changed, refresh the closure queue.");

    private sealed class ApprovedOutcome
    {
        public required Grievance Case { get; init; }
        public required GrievanceOutcomeProposal Proposal { get; init; }
        public required GrievanceOutcomeReview Review { get; init; }
    }
    public sealed record ShareRequest(Guid ReviewId, string? Message);
    public sealed record CloseRequest(Guid ReviewId);
}

internal sealed record SharedOutcome(string Message, DateTimeOffset SharedAt);
