using CGMS.Application.Features.Audit;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Compliance;

internal sealed record ReviewDetails(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceReviewDecision>))] ComplianceReviewDecision Decision,
    string? Note, DateTimeOffset ReviewedAt);

public sealed class ComplianceReviewService(IWorkflowStore database, WorkflowAuditService audit)
{
    private static IQueryable<ComplianceTask> InScopeTasks(IWorkflowStore database, RoleScope scope) =>
        from task in database.Query<ComplianceTask>()
        join obligation in ComplianceObligationService.InScopeObligations(database, scope) on task.ObligationId equals obligation.Id
        select task;

    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var queue = from task in InScopeTasks(database, scope).AsNoTracking()
                    where task.Status == ComplianceTaskStatus.AwaitingReview
                    join owner in database.Query<User>() on task.OwnerId equals owner.Id
                    join obligation in database.Query<ComplianceObligation>() on task.ObligationId equals obligation.Id
                    join department in database.Query<Department>() on obligation.DepartmentId equals department.Id
                    from evidence in database.Query<ComplianceEvidence>().Where(item => item.TaskId == task.Id)
                        .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id).Take(1)
                    orderby evidence.SubmittedAt, evidence.Id
                    select new QueueItem(task.Id, obligation.Id, obligation.Title, obligation.Description,
                        obligation.SourceReference, department.Name, owner.DisplayName, task.DueDate, task.ProgressNote,
                        new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt));
        return Success(await queue.ToArrayAsync(cancellationToken));
    }

    public async Task<WorkflowResult> RecordDecisionAsync(RoleScope scope, Guid taskId, ReviewRequest request,
        CancellationToken cancellationToken)
    {
        var task = await InScopeTasks(database, scope).AsTracking()
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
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

        var latestEvidenceId = await database.Query<ComplianceEvidence>().Where(item => item.TaskId == task.Id)
            .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id)
            .Select(item => (Guid?)item.Id).FirstOrDefaultAsync(cancellationToken);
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
        database.Add(new ComplianceReview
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
    private sealed record QueueItem(Guid TaskId, Guid ObligationId, string Title, string Description, string? SourceReference,
        string DepartmentName, string OwnerName, DateOnly DueDate, string? ProgressNote, EvidenceInfo Evidence);
}
