using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Grievances;

internal static class GrievanceReviewEndpoints
{
    public static void MapGrievanceReviews(this WebApplication app)
    {
        var reviews = app.MapGroup("/api/grievance-reviews").RequireAuthorization();
        reviews.AddEndpointFilter((context, next) => RoleScopeFilter.InvokeAsync(context, next, RoleNames.GrievanceReviewer));
        reviews.MapGet("", GetQueueAsync);
        reviews.MapGet("/{reference}", GetReviewAsync);
        reviews.MapPost("/{reference}/decision", DecideAsync)
            .WithMetadata(new RequestSizeLimitAttribute(32_768)).AddEndpointFilter<CsrfValidationFilter>();
    }

    internal static IQueryable<Grievance> InScope(CgmsDbContext database, RoleScope scope) =>
        database.Grievances.Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    private static IQueryable<ReviewItem> Pending(CgmsDbContext database, IQueryable<Grievance> cases) =>
        from item in cases
        where item.Status == GrievanceStatus.AwaitingReview
        from proposal in database.GrievanceOutcomeProposals.Where(proposal => proposal.GrievanceId == item.Id)
            .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id).Take(1)
        join officer in database.Users on proposal.ProposedById equals officer.Id
        join department in database.Departments on item.DepartmentId equals department.Id into departments
        from department in departments.DefaultIfEmpty()
        orderby proposal.SubmittedAt, item.Reference
        select new ReviewItem(item.Reference, item.Subject, item.Category, department == null ? null : department.Name,
            proposal.Id, officer.DisplayName, proposal.SubmittedAt);

    private static async Task<IResult> GetQueueAsync(HttpContext context, CgmsDbContext database, CancellationToken cancellationToken)
    {
        var cases = InScope(database, context.Features.Get<RoleScope>()!).AsNoTracking();
        return TypedResults.Ok(await Pending(database, cases).ToArrayAsync(cancellationToken));
    }

    private static async Task<IResult> GetReviewAsync(string reference, HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        var cases = InScope(database, context.Features.Get<RoleScope>()!).AsNoTracking()
            .Where(item => item.Reference == normalized);
        var review = await Pending(database, cases).SingleOrDefaultAsync(cancellationToken);
        if (review is null) return Unavailable();

        var current = cases.Where(item => item.Status == GrievanceStatus.AwaitingReview &&
            database.GrievanceOutcomeProposals.Where(proposal => proposal.GrievanceId == item.Id)
                .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id)
                .Select(proposal => proposal.Id).FirstOrDefault() == review.ProposalId);
        var detail = await (from item in current
                            join proposal in database.GrievanceOutcomeProposals on item.Id equals proposal.GrievanceId
                            where proposal.Id == review.ProposalId
                            select new { item.Description, Proposal = proposal.Text }).SingleOrDefaultAsync(cancellationToken);
        if (detail is null) return Changed();

        var notes = await (from note in database.GrievanceInvestigationNotes
                           join item in current on note.GrievanceId equals item.Id
                           join author in database.Users on note.AuthorId equals author.Id
                           orderby note.CreatedAt descending, note.Id descending
                           select new { note.Id, note.Text, note.CreatedAt, Author = author.DisplayName })
            .ToArrayAsync(cancellationToken);
        return TypedResults.Ok(new { Case = review, detail.Description, detail.Proposal, Notes = notes });
    }

    private static async Task<IResult> DecideAsync(string reference, DecisionRequest request, HttpContext context,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        var feedback = string.IsNullOrWhiteSpace(request.Feedback) ? null : request.Feedback.Trim();
        if (request.ProposalId == Guid.Empty || feedback?.Length > 4000 || feedback?.Contains('\0') == true ||
            (!request.Approve && feedback is null))
        {
            return TypedResults.BadRequest(new { Error = "Select a proposal and use up to 4,000 characters for feedback. Feedback is required when requesting changes." });
        }

        var normalized = reference.Trim().ToUpperInvariant();
        var scope = context.Features.Get<RoleScope>()!;
        var cases = InScope(database, scope).Where(item => item.Reference == normalized);
        if (!await cases.AnyAsync(cancellationToken)) return Unavailable();

        var status = request.Approve ? GrievanceStatus.Resolved : GrievanceStatus.Investigating;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await cases.Where(item => item.Status == GrievanceStatus.AwaitingReview &&
                    database.GrievanceOutcomeProposals.Where(proposal => proposal.GrievanceId == item.Id)
                        .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id)
                        .Select(proposal => proposal.Id).FirstOrDefault() == request.ProposalId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, status), cancellationToken);
            if (updated == 0) return Changed();

            database.GrievanceOutcomeReviews.Add(new GrievanceOutcomeReview
            {
                ProposalId = request.ProposalId, ReviewerId = scope.UserId, Approved = request.Approve,
                Feedback = feedback, ReviewedAt = DateTimeOffset.UtcNow
            });
            WorkflowAudit.Grievance(database, context, request.Approve ? "Outcome approved" : "Outcome changes requested", reference,
                new WorkflowAudit.Change("Status", status.ToString(), "Awaiting review"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return TypedResults.Ok(new { Status = status.ToString() });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_GrievanceOutcomeReviews_ProposalId" })
        {
            return Changed();
        }
    }

    private static IResult Unavailable() =>
        TypedResults.NotFound(new { Error = "This grievance is unavailable in your review queue." });

    private static IResult Changed() =>
        TypedResults.Conflict(new { Error = "This proposal changed or was already reviewed. Refresh the queue and try again." });

    private sealed record DecisionRequest(Guid ProposalId, [property: JsonRequired] bool Approve, string? Feedback);
    private sealed record ReviewItem(string Reference, string Subject, string? Category, string? Department,
        Guid ProposalId, string Officer, DateTimeOffset SubmittedAt);
}
