using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Compliance;

internal static class ComplianceEndpoints
{
    public static void MapComplianceEndpoints(this WebApplication app)
    {
        var compliance = app.MapGroup("/api/compliance").RequireAuthorization();
        compliance.AddEndpointFilter((context, next) => RoleScopeFilter.InvokeAsync(context, next, RoleNames.ComplianceManager));
        compliance.MapGet("/register", GetRegisterAsync);
        compliance.MapGet("/obligations/{obligationId:guid}", GetObligationAsync);
        compliance.MapGet("/obligations/{obligationId:guid}/tasks/{taskId:guid}/evidence/{evidenceId:guid}", DownloadEvidenceAsync);

        var writes = compliance.MapGroup("");
        writes.WithMetadata(new RequestSizeLimitAttribute(32_768));
        writes.AddEndpointFilter<CsrfValidationFilter>();
        writes.MapPost("/obligations", CreateObligationAsync);
        writes.MapPost("/obligations/{obligationId:guid}/tasks", AssignTaskAsync);
        ReviewQueueEndpoints.MapReviewQueue(compliance, writes);
    }

    private static async Task<IResult> GetRegisterAsync(HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var scope = context.Features.Get<RoleScope>()!;
        var departments = await database.Departments.AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name)
            .Select(department => new { department.Id, department.Name }).ToArrayAsync(cancellationToken);
        var assignees = await EligibleAssignees(database).AsNoTracking()
            .Where(user => scope.OrganizationWide || scope.DepartmentIds.Contains(user.DepartmentId!.Value))
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Email)
            .Select(user => new { user.Id, user.DisplayName, user.Email, user.DepartmentId }).ToArrayAsync(cancellationToken);
        var obligations = await ReadObligations(database, InScopeObligations(database, scope)).ToArrayAsync(cancellationToken);
        return TypedResults.Ok(new { Departments = departments, Assignees = assignees, Obligations = obligations });
    }

    private static async Task<IResult> GetObligationAsync(Guid obligationId, HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var records = InScopeObligations(database, context.Features.Get<RoleScope>()!)
            .Where(item => item.Id == obligationId);
        var obligation = await ReadObligations(database, records).SingleOrDefaultAsync(cancellationToken);
        return obligation is null ? Results.NotFound() : Results.Ok(obligation);
    }

    internal static IQueryable<ComplianceObligation> InScopeObligations(CgmsDbContext database, RoleScope scope) =>
        database.ComplianceObligations.AsNoTracking()
            .Where(obligation => scope.OrganizationWide || scope.DepartmentIds.Contains(obligation.DepartmentId));

    private static IQueryable<ObligationDetails> ReadObligations(CgmsDbContext database,
        IQueryable<ComplianceObligation> records) =>
        from obligation in records
        orderby obligation.Title, obligation.Id
        select new ObligationDetails(obligation.Id, obligation.DepartmentId, obligation.Title, obligation.Description,
            obligation.SourceReference,
            (from task in database.ComplianceTasks
             join owner in database.Users on task.OwnerId equals owner.Id
             where task.ObligationId == obligation.Id
             orderby task.DueDate, owner.DisplayName, task.Id
             select new TaskDetails(task.Id, owner.Id, owner.DisplayName, task.DueDate, task.Status, task.ProgressNote,
                 (from evidence in database.ComplianceEvidence
                  where evidence.TaskId == task.Id
                  orderby evidence.SubmittedAt descending, evidence.Id
                  select new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)).ToList())).ToList());

    private static Task<IResult> DownloadEvidenceAsync(Guid obligationId, Guid taskId, Guid evidenceId,
        HttpContext context, CgmsDbContext database, CancellationToken cancellationToken)
    {
        var authorizedTasks = from task in database.ComplianceTasks
                              join obligation in InScopeObligations(database, context.Features.Get<RoleScope>()!)
                                  on task.ObligationId equals obligation.Id
                              where obligation.Id == obligationId && task.Id == taskId
                              select task.Id;
        return EvidenceFiles.DownloadAsync(database.ComplianceEvidence.AsNoTracking()
            .Where(evidence => evidence.Id == evidenceId && evidence.TaskId == taskId && authorizedTasks.Contains(evidence.TaskId)),
            context, cancellationToken);
    }

    private static IQueryable<User> EligibleAssignees(CgmsDbContext database) =>
        database.Users.Where(user => user.IsActive && user.PasswordHash != null && user.DepartmentId != null);

    private static async Task<IResult> CreateObligationAsync(CreateObligationRequest request, HttpContext context,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        if (!context.Features.Get<RoleScope>()!.Includes(request.DepartmentId))
        {
            return TypedResults.Forbid();
        }

        var title = request.Title?.Trim();
        var description = request.Description?.Trim();
        var source = request.SourceReference?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 250)
        {
            return TypedResults.BadRequest(new { Error = "Enter an obligation title of 1 to 250 characters." });
        }

        if (string.IsNullOrEmpty(description) || description.Length > 4_000)
        {
            return TypedResults.BadRequest(new { Error = "Enter a description of 1 to 4,000 characters." });
        }

        if (source?.Length > 500)
        {
            return TypedResults.BadRequest(new { Error = "Use 500 characters or fewer for the source reference." });
        }

        if (!await database.Departments.AnyAsync(department => department.Id == request.DepartmentId, cancellationToken))
        {
            return TypedResults.BadRequest(new { Error = "Choose a valid department." });
        }

        var obligation = new ComplianceObligation
        {
            DepartmentId = request.DepartmentId,
            Title = title,
            Description = description,
            SourceReference = string.IsNullOrEmpty(source) ? null : source
        };
        database.ComplianceObligations.Add(obligation);
        WorkflowAudit.Record(database, context, "compliance", "Obligation created", "Obligation", obligation.Id.ToString(),
            new("Title", title), new("Department ID", request.DepartmentId.ToString()));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_ComplianceObligations_Departments_DepartmentId" })
        {
            return TypedResults.Conflict(new { Error = "The selected department changed. Refresh and try again." });
        }

        return TypedResults.Created($"/api/compliance/obligations/{obligation.Id}",
            new ObligationDetails(obligation.Id, obligation.DepartmentId, obligation.Title, obligation.Description,
                obligation.SourceReference, []));
    }

    private static async Task<IResult> AssignTaskAsync(Guid obligationId, AssignTaskRequest request,
        HttpContext context, CgmsDbContext database, CancellationToken cancellationToken)
    {
        var departmentId = await InScopeObligations(database, context.Features.Get<RoleScope>()!)
            .Where(obligation => obligation.Id == obligationId)
            .Select(obligation => (Guid?)obligation.DepartmentId).SingleOrDefaultAsync(cancellationToken);
        if (departmentId is null)
        {
            return TypedResults.NotFound(new { Error = "The obligation is unavailable." });
        }

        if (request.DueDate is not DateOnly dueDate || dueDate == DateOnly.MinValue || dueDate == DateOnly.MaxValue)
        {
            return TypedResults.BadRequest(new { Error = "Enter a valid due date." });
        }

        var owner = await EligibleAssignees(database)
            .Where(user => user.Id == request.OwnerId && user.DepartmentId == departmentId)
            .Select(user => new { user.Id, user.DisplayName }).SingleOrDefaultAsync(cancellationToken);
        if (owner is null)
        {
            return TypedResults.BadRequest(new { Error = "Choose an active user from the obligation’s department." });
        }

        var task = new ComplianceTask { ObligationId = obligationId, OwnerId = owner.Id, DueDate = dueDate };
        database.ComplianceTasks.Add(task);
        WorkflowAudit.ComplianceTask(database, context, "Task assigned", task.Id,
            new("Obligation ID", obligationId.ToString()), new("Owner", owner.DisplayName),
            new("Owner ID", owner.Id.ToString()), new("Due date", dueDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
            new("Status", "Assigned"));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return TypedResults.Conflict(new { Error = "The obligation or user changed. Refresh and try again." });
        }

        return TypedResults.Json(new TaskDetails(task.Id, task.OwnerId, owner.DisplayName, task.DueDate, task.Status, null, []),
            statusCode: StatusCodes.Status201Created);
    }

    private sealed record CreateObligationRequest(Guid DepartmentId, string? Title, string? Description,
        string? SourceReference);
    private sealed record AssignTaskRequest(Guid OwnerId, DateOnly? DueDate);
    private sealed record ObligationDetails(Guid Id, Guid DepartmentId, string Title, string Description,
        string? SourceReference, List<TaskDetails> Tasks);
    private sealed record TaskDetails(Guid Id, Guid OwnerId, string OwnerName, DateOnly DueDate,
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        string? ProgressNote, List<EvidenceInfo> Evidence);
}
