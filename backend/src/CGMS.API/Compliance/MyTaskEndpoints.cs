using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Compliance;

internal static class MyTaskEndpoints
{
    public static void MapMyComplianceTasks(this WebApplication app)
    {
        var tasks = app.MapGroup("/api/compliance/my-tasks").RequireAuthorization();
        tasks.AddEndpointFilter((context, next) => RoleScopeFilter.InvokeAsync(context, next, RoleNames.ComplianceOwner));
        tasks.MapGet("", GetTasksAsync);
        tasks.MapGet("/{taskId:guid}/evidence/{evidenceId:guid}", DownloadEvidenceAsync);
        tasks.MapPut("/{taskId:guid}/progress", UpdateProgressAsync)
            .WithMetadata(new RequestSizeLimitAttribute(16_384))
            .AddEndpointFilter<CsrfValidationFilter>();
        tasks.MapPost("/{taskId:guid}/evidence", SubmitEvidenceAsync)
            .WithMetadata(new RequestSizeLimitAttribute(EvidenceFiles.MaximumSize + 32_768));
    }

    private static IQueryable<ComplianceTask> OwnedTasks(CgmsDbContext database, RoleScope scope) =>
        database.ComplianceTasks.Where(task => task.OwnerId == scope.UserId &&
            database.ComplianceObligations.Any(obligation => obligation.Id == task.ObligationId &&
                (scope.OrganizationWide || scope.DepartmentIds.Contains(obligation.DepartmentId))));

    private static async Task<IResult> GetTasksAsync(HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var tasks = from task in OwnedTasks(database, context.Features.Get<RoleScope>()!).AsNoTracking()
                    join obligation in database.ComplianceObligations on task.ObligationId equals obligation.Id
                    join department in database.Departments on obligation.DepartmentId equals department.Id
                    orderby task.DueDate, obligation.Title, task.Id
                    select new OwnedTask(task.Id, obligation.Title, obligation.Description, obligation.SourceReference,
                        department.Name, task.DueDate, task.Status, task.ProgressNote,
                        (from evidence in database.ComplianceEvidence
                         where evidence.TaskId == task.Id
                         orderby evidence.SubmittedAt descending, evidence.Id
                         select new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)).ToList(),
                        (from review in database.ComplianceReviews
                         join evidence in database.ComplianceEvidence on review.EvidenceId equals evidence.Id
                         where evidence.TaskId == task.Id
                         orderby review.ReviewedAt descending, review.Id descending
                         select new ReviewDetails(review.Decision, review.Note, review.ReviewedAt)).FirstOrDefault());
        return TypedResults.Ok(await tasks.ToArrayAsync(cancellationToken));
    }

    private static async Task<IResult> UpdateProgressAsync(Guid taskId, ProgressRequest request, HttpContext context,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        var note = request.Note?.Trim();
        if (note?.Length > 2000)
        {
            return TypedResults.BadRequest(new { Error = "Use 2,000 characters or fewer for the progress note." });
        }

        var task = await OwnedTasks(database, context.Features.Get<RoleScope>()!)
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null)
        {
            return TypedResults.NotFound(new { Error = "The task is unavailable." });
        }

        if (!CanUpdate(task.Status))
        {
            return TypedResults.Conflict(new { Error = "Progress can be updated while work is open." });
        }

        var newNote = string.IsNullOrEmpty(note) ? null : note;
        if (task.Status != ComplianceTaskStatus.InProgress || task.ProgressNote != newNote)
        {
            List<WorkflowAudit.Change> changes = [];
            if (task.Status != ComplianceTaskStatus.InProgress)
                changes.Add(new("Status", "In progress", task.Status.ToString()));
            if (task.ProgressNote != newNote)
                changes.Add(new("Progress note", newNote is null ? "Cleared" : "Updated"));
            WorkflowAudit.ComplianceTask(database, context, "Task progress updated", task.Id, [.. changes]);
        }
        task.Status = ComplianceTaskStatus.InProgress;
        task.ProgressNote = newNote;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TaskChanged();
        }

        return TypedResults.Ok(new ProgressResult(task.Status, task.ProgressNote));
    }

    private static async Task<IResult> SubmitEvidenceAsync(Guid taskId, IFormFile file, [FromForm] string? note,
        HttpContext context, CgmsDbContext database, CancellationToken cancellationToken)
    {
        var scope = context.Features.Get<RoleScope>()!;
        var task = await OwnedTasks(database, scope).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null)
        {
            return TypedResults.NotFound(new { Error = "The task is unavailable." });
        }

        if (!CanUpdate(task.Status))
        {
            return TypedResults.Conflict(new { Error = "This task is already awaiting review or is complete." });
        }

        if (file.Length is <= 0 or > EvidenceFiles.MaximumSize)
        {
            return TypedResults.BadRequest(new { Error = "Choose a file larger than 0 bytes and no larger than 5 MB." });
        }

        var fileName = EvidenceFiles.GetFileName(file);
        note = note?.Trim();
        if (fileName.Length is 0 or > 240 || note?.Length > 2000)
        {
            return TypedResults.BadRequest(new { Error = "Use a filename of up to 240 characters and a note of up to 2,000 characters." });
        }

        var contents = new byte[(int)file.Length];
        await using (var input = file.OpenReadStream())
        {
            await input.ReadExactlyAsync(contents, cancellationToken);
        }

        if (!EvidenceFiles.IsSupported(fileName, contents))
        {
            return TypedResults.BadRequest(new { Error = "Upload a PDF, PNG, JPEG, or UTF-8 text file." });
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
        WorkflowAudit.ComplianceTask(database, context, "Evidence submitted", task.Id,
            new WorkflowAudit.Change("Status", "Awaiting review", task.Status.ToString()));
        task.Status = ComplianceTaskStatus.AwaitingReview;
        database.ComplianceEvidence.Add(evidence);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TaskChanged();
        }

        return TypedResults.Json(new SubmissionResult(task.Status,
            new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)),
            statusCode: StatusCodes.Status201Created);
    }

    private static Task<IResult> DownloadEvidenceAsync(Guid taskId, Guid evidenceId, HttpContext context,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        var tasks = OwnedTasks(database, context.Features.Get<RoleScope>()!);
        return EvidenceFiles.DownloadAsync(database.ComplianceEvidence.AsNoTracking()
            .Where(evidence => evidence.Id == evidenceId && evidence.TaskId == taskId
                && tasks.Any(task => task.Id == taskId)), context, cancellationToken);
    }

    private static bool CanUpdate(ComplianceTaskStatus status) =>
        status is ComplianceTaskStatus.Assigned or ComplianceTaskStatus.InProgress or ComplianceTaskStatus.ChangesRequested;

    private static IResult TaskChanged() =>
        TypedResults.Conflict(new { Error = "This task changed. Refresh and try again." });

    private sealed record ProgressRequest([property: JsonRequired] string? Note);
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
