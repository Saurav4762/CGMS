using CGMS.Application.Features.Audit;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Compliance;

internal sealed record ReviewDetails(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceReviewDecision>))] ComplianceReviewDecision Decision,
    string? Note, DateTimeOffset ReviewedAt);

public sealed class ComplianceReviewService(IComplianceReviewRepository reviews, IWorkflowStore database, WorkflowAuditService audit)
{
    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken) =>
        Success(await reviews.GetQueueAsync(scope, cancellationToken));

    public async Task<WorkflowResult> RecordDecisionAsync(RoleScope scope, Guid taskId, ReviewRequest request,
        CancellationToken cancellationToken)
    {
        var task = await reviews.FindTaskForReviewAsync(scope, taskId, cancellationToken);
        if (task is null)
        {
            return Missing("The task is unavailable.");
        }

        if (request.Decision is not (nameof(ComplianceReviewDecision.Approved) or nameof(ComplianceReviewDecision.ChangesRequested)))
        {
            return Invalid("Choose Approve or Request changes.");
        }

        var decision = Enum.Parse<ComplianceReviewDecision>(request.Decision);
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > 2000 || (decision == ComplianceReviewDecision.ChangesRequested && note is null))
        {
            return Invalid("Describe the requested changes in 1 to 2,000 characters. An approval note is optional.");
        }

        if (task.Status != ComplianceTaskStatus.AwaitingReview)
        {
            return ReviewChanged();
        }

        var latestEvidenceId = await reviews.GetLatestEvidenceIdAsync(task.Id, cancellationToken);
        if (latestEvidenceId is null || latestEvidenceId != request.EvidenceId)
        {
            return ReviewChanged();
        }

        var reviewedAt = DateTimeOffset.UtcNow;
        var approved = decision == ComplianceReviewDecision.Approved;
        audit.ComplianceTask(scope, approved ? "Task approved" : "Task changes requested", task.Id,
            new WorkflowAuditService.Change("Status", approved ? "Completed" : "Changes requested", "Awaiting review"));
        task.Status = approved ? ComplianceTaskStatus.Completed : ComplianceTaskStatus.ChangesRequested;
        task.CompletedAt = approved ? reviewedAt : null;
        reviews.AddReview(new ComplianceReview
        {
            EvidenceId = latestEvidenceId.Value,
            ReviewerId = scope.UserId,
            Decision = decision,
            Note = note,
            ReviewedAt = reviewedAt
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.ConcurrentWrite)
        {
            return ReviewChanged();
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.EvidenceReview })
        {
            return ReviewChanged();
        }

        return Success(new ReviewDetails(decision, note, reviewedAt));
    }

    private WorkflowResult ReviewChanged() =>
        Conflict("The submission changed or has already been reviewed. Refresh the queue and try again.");

    public sealed record ReviewRequest(Guid EvidenceId, string? Decision, string? Note);
}
