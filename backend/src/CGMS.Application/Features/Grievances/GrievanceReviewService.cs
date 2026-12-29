using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Deadlines;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceReviewService(IGrievanceReviewRepository reviews, IWorkflowStore database, WorkflowAuditService audit,
    WorkflowDeadlineService deadlines)
{
    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken) =>
        Success(await reviews.GetQueueAsync(scope, cancellationToken));

    public async Task<WorkflowResult> GetHistoryAsync(RoleScope scope, string reference, long? before, CancellationToken cancellationToken)
    {
        if (await reviews.FindPendingReviewAsync(scope, reference, cancellationToken) is null) return Unavailable();
        return await audit.ReadAsync("grievance", reference, before, cancellationToken, grievanceScope: scope);
    }

    public async Task<WorkflowResult> GetReviewAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var review = await reviews.FindPendingReviewAsync(scope, reference, cancellationToken);
        if (review is null) return Unavailable();

        var detail = await reviews.ReadCurrentDetailAsync(scope, reference, review, cancellationToken);
        if (detail is null) return Changed();
        var targets = await deadlines.GetGrievanceTargetsAsync(detail.CaseSubmittedAt, cancellationToken);
        return Success(new { detail.Case, detail.Description, detail.Proposal, detail.Notes, Targets = targets });
    }

    public async Task<WorkflowResult> DecideAsync(RoleScope scope, string reference, DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var feedback = string.IsNullOrWhiteSpace(request.Feedback) ? null : request.Feedback.Trim();
        if (request.ProposalId == Guid.Empty || feedback?.Length > 4000 || feedback?.Contains('\0') == true ||
            (!request.Approve && feedback is null))
        {
            return Invalid("Select a proposal and use up to 4,000 characters for feedback. Feedback is required when requesting changes.");
        }

        var pending = await reviews.FindPendingReviewAsync(scope, reference, cancellationToken);
        if (pending is null) return Unavailable();
        if (pending.ProposalId != request.ProposalId) return Changed();

        var status = request.Approve ? GrievanceStatus.Resolved : GrievanceStatus.Investigating;
        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await reviews.SetStatusForCurrentProposalAsync(scope, reference, request.ProposalId, status,
                cancellationToken);
            if (updated == 0) return Changed();

            reviews.AddReview(new GrievanceOutcomeReview
            {
                ProposalId = request.ProposalId, ReviewerId = scope.UserId, Approved = request.Approve,
                Feedback = feedback, ReviewedAt = DateTimeOffset.UtcNow
            });
            audit.Grievance(scope, request.Approve ? "Outcome approved" : "Outcome changes requested", reference,
                new WorkflowAuditService.Change("Status", status.ToString(), "Awaiting review"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { Status = status.ToString() });
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.OutcomeReview })
        {
            return Changed();
        }
    }

    private WorkflowResult Unavailable() =>
        Missing("This grievance is unavailable in your review queue.");

    private WorkflowResult Changed() =>
        Conflict("This proposal changed or was already reviewed. Refresh the queue and try again.");

    public sealed record DecisionRequest(Guid ProposalId, [property: JsonRequired] bool Approve, string? Feedback);
}
