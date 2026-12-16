using System.Text.Json.Serialization;
using CGMS.API.Compliance;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Controllers;

internal sealed record ReviewDetails(
    [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceReviewDecision>))] ComplianceReviewDecision Decision,
    string? Note, DateTimeOffset ReviewedAt);

[ApiController]
[Route("api/compliance/review-queue")]
[Authorize]
[RequireRoleScope(RoleNames.ComplianceManager)]
public sealed class ComplianceReviewController(CgmsDbContext database) : ControllerBase
{
    private static IQueryable<ComplianceTask> InScopeTasks(CgmsDbContext database, RoleScope scope) =>
        from task in database.ComplianceTasks
        join obligation in ComplianceController.InScopeObligations(database, scope) on task.ObligationId equals obligation.Id
        select task;

    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken)
    {
        var scope = HttpContext.Features.Get<RoleScope>()!;
        var queue = from task in InScopeTasks(database, scope).AsNoTracking()
                    where task.Status == ComplianceTaskStatus.AwaitingReview
                    join owner in database.Users on task.OwnerId equals owner.Id
                    join obligation in database.ComplianceObligations on task.ObligationId equals obligation.Id
                    join department in database.Departments on obligation.DepartmentId equals department.Id
                    from evidence in database.ComplianceEvidence.Where(item => item.TaskId == task.Id)
                        .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id).Take(1)
                    orderby evidence.SubmittedAt, evidence.Id
                    select new QueueItem(task.Id, obligation.Id, obligation.Title, obligation.Description,
                        obligation.SourceReference, department.Name, owner.DisplayName, task.DueDate, task.ProgressNote,
                        new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt));
        return Ok(await queue.ToArrayAsync(cancellationToken));
    }

    [HttpPost("{taskId:guid}/decision")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> RecordDecisionAsync(Guid taskId, ReviewRequest request,
        CancellationToken cancellationToken)
    {
        var scope = HttpContext.Features.Get<RoleScope>()!;
        var task = await InScopeTasks(database, scope).AsTracking()
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null)
        {
            return NotFound(new { Error = "The task is unavailable." });
        }

        if (request.Decision is not (nameof(ComplianceReviewDecision.Approved) or nameof(ComplianceReviewDecision.ChangesRequested)))
        {
            return BadRequest(new { Error = "Choose Approve or Request changes." });
        }

        var decision = Enum.Parse<ComplianceReviewDecision>(request.Decision);
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > 2000 || (decision == ComplianceReviewDecision.ChangesRequested && note is null))
        {
            return BadRequest(new { Error = "Describe the requested changes in 1 to 2,000 characters. An approval note is optional." });
        }

        if (task.Status != ComplianceTaskStatus.AwaitingReview)
        {
            return ReviewChanged();
        }

        var latestEvidenceId = await database.ComplianceEvidence.Where(item => item.TaskId == task.Id)
            .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id)
            .Select(item => (Guid?)item.Id).FirstOrDefaultAsync(cancellationToken);
        if (latestEvidenceId is null || latestEvidenceId != request.EvidenceId)
        {
            return ReviewChanged();
        }

        var reviewedAt = DateTimeOffset.UtcNow;
        var approved = decision == ComplianceReviewDecision.Approved;
        WorkflowAudit.ComplianceTask(database, HttpContext, approved ? "Task approved" : "Task changes requested", task.Id,
            new WorkflowAudit.Change("Status", approved ? "Completed" : "Changes requested", "Awaiting review"));
        task.Status = approved ? ComplianceTaskStatus.Completed : ComplianceTaskStatus.ChangesRequested;
        task.CompletedAt = approved ? reviewedAt : null;
        database.ComplianceReviews.Add(new ComplianceReview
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
        catch (DbUpdateConcurrencyException)
        {
            return ReviewChanged();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_ComplianceReviews_EvidenceId" })
        {
            return ReviewChanged();
        }

        return Ok(new ReviewDetails(decision, note, reviewedAt));
    }

    private IActionResult ReviewChanged() =>
        Conflict(new { Error = "The submission changed or has already been reviewed. Refresh the queue and try again." });

    public sealed record ReviewRequest(Guid EvidenceId, string? Decision, string? Note);
    private sealed record QueueItem(Guid TaskId, Guid ObligationId, string Title, string Description, string? SourceReference,
        string DepartmentName, string OwnerName, DateOnly DueDate, string? ProgressNote, EvidenceInfo Evidence);
}
