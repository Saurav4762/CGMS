using CGMS.Application.Features.Audit;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Compliance;

public sealed class ComplianceTaskService(IWorkflowStore database, WorkflowAuditService audit)
{
    internal static IQueryable<ComplianceTask> OwnedTasks(IWorkflowStore database, RoleScope scope) =>
        database.Query<ComplianceTask>().Where(task => task.OwnerId == scope.UserId &&
            database.Query<ComplianceObligation>().Any(obligation => obligation.Id == task.ObligationId &&
                (scope.OrganizationWide || scope.DepartmentIds.Contains(obligation.DepartmentId))));

    public async Task<WorkflowResult> GetTasksAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var tasks = from task in OwnedTasks(database, scope).AsNoTracking()
                    join obligation in database.Query<ComplianceObligation>() on task.ObligationId equals obligation.Id
                    join department in database.Query<Department>() on obligation.DepartmentId equals department.Id
                    orderby task.DueDate, obligation.Title, task.Id
                    select new OwnedTask(task.Id, obligation.Title, obligation.Description, obligation.SourceReference,
                        department.Name, task.DueDate, task.Status, task.ProgressNote,
                        (from evidence in database.Query<ComplianceEvidence>()
                         where evidence.TaskId == task.Id
                         orderby evidence.SubmittedAt descending, evidence.Id
                         select new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)).ToList(),
                        (from review in database.Query<ComplianceReview>()
                         join evidence in database.Query<ComplianceEvidence>() on review.EvidenceId equals evidence.Id
                         where evidence.TaskId == task.Id
                         orderby review.ReviewedAt descending, review.Id descending
                         select new ReviewDetails(review.Decision, review.Note, review.ReviewedAt)).FirstOrDefault());
        return Success(await tasks.ToArrayAsync(cancellationToken));
    }

    public async Task<WorkflowResult> UpdateProgressAsync(RoleScope scope, Guid taskId, ProgressRequest request,
        CancellationToken cancellationToken)
    {
        var note = request.Note?.Trim();
        if (note?.Length > 2000)
        {
            return Invalid("Use 2,000 characters or fewer for the progress note.");
        }

        var task = await OwnedTasks(database, scope)
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null)
        {
            return Missing("The task is unavailable.");
        }

        if (!CanUpdate(task.Status))
        {
            return Conflict("Progress can be updated while work is open.");
        }

        var newNote = string.IsNullOrEmpty(note) ? null : note;
        if (task.Status != ComplianceTaskStatus.InProgress || task.ProgressNote != newNote)
        {
            List<WorkflowAuditService.Change> changes = [];
            if (task.Status != ComplianceTaskStatus.InProgress)
                changes.Add(new("Status", "In progress", task.Status.ToString()));
            if (task.ProgressNote != newNote)
                changes.Add(new("Progress note", newNote is null ? "Cleared" : "Updated"));
            audit.ComplianceTask(scope, "Task progress updated", task.Id, [.. changes]);
        }
        task.Status = ComplianceTaskStatus.InProgress;
        task.ProgressNote = newNote;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.ConcurrentWrite)
        {
            return TaskChanged();
        }

        return Success(new ProgressResult(task.Status, task.ProgressNote));
    }

    public async Task<WorkflowResult> SubmitEvidenceAsync(RoleScope scope, Guid taskId, EvidenceUpload file, string? note,
        CancellationToken cancellationToken)
    {
        var task = await OwnedTasks(database, scope).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null)
        {
            return Missing("The task is unavailable.");
        }

        if (!CanUpdate(task.Status))
        {
            return Conflict("This task is already awaiting review or is complete.");
        }

        if (file.Length is <= 0 or > EvidenceFiles.MaximumSize)
        {
            return Invalid("Choose a file larger than 0 bytes and no larger than 5 MB.");
        }

        var fileName = EvidenceFiles.GetFileName(file.FileName);
        note = note?.Trim();
        if (fileName.Length is 0 or > 240 || note?.Length > 2000)
        {
            return Invalid("Use a filename of up to 240 characters and a note of up to 2,000 characters.");
        }

        var contents = new byte[(int)file.Length];
        await using (var input = file.OpenReadStream())
        {
            await input.ReadExactlyAsync(contents, cancellationToken);
        }

        if (!EvidenceFiles.IsSupported(fileName, contents))
        {
            return Invalid("Upload a PDF, PNG, JPEG, or UTF-8 text file.");
        }

        var evidence = new ComplianceEvidence
        {
            TaskId = task.Id,
            SubmittedById = scope.UserId,
            FileName = fileName,
            Content = contents,
            Note = string.IsNullOrEmpty(note) ? null : note,
            SubmittedAt = DateTimeOffset.UtcNow
        };
        audit.ComplianceTask(scope, "Evidence submitted", task.Id,
            new WorkflowAuditService.Change("Status", "Awaiting review", task.Status.ToString()));
        task.Status = ComplianceTaskStatus.AwaitingReview;
        database.Add(evidence);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.ConcurrentWrite)
        {
            return TaskChanged();
        }

        return Created(new SubmissionResult(task.Status,
            new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)));
    }

    public Task<WorkflowResult> DownloadEvidenceAsync(RoleScope scope, Guid taskId, Guid evidenceId,
        CancellationToken cancellationToken)
    {
        var tasks = OwnedTasks(database, scope);
        return EvidenceFiles.DownloadAsync(database.Query<ComplianceEvidence>().AsNoTracking()
            .Where(evidence => evidence.Id == evidenceId && evidence.TaskId == taskId
                && tasks.Any(task => task.Id == taskId)), cancellationToken);
    }

    private static bool CanUpdate(ComplianceTaskStatus status) =>
        status is ComplianceTaskStatus.Assigned or ComplianceTaskStatus.InProgress or ComplianceTaskStatus.ChangesRequested;

    private WorkflowResult TaskChanged() =>
        Conflict("This task changed. Refresh and try again.");

    public sealed record ProgressRequest([property: JsonRequired] string? Note);
    private sealed record ProgressResult(
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        string? ProgressNote);
    private sealed record SubmissionResult(
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        EvidenceInfo Evidence);
    private sealed record OwnedTask(Guid Id, string Title, string Description, string? SourceReference, string DepartmentName,
        DateOnly DueDate,
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        string? ProgressNote, List<EvidenceInfo> Evidence, ReviewDetails? LatestReview);
}
