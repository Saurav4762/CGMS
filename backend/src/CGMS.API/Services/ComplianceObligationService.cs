using System.Text.Json.Serialization;
using CGMS.API.Compliance;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CGMS.API.Services.WorkflowResult;

namespace CGMS.API.Services;

public sealed class ComplianceObligationService(CgmsDbContext database, WorkflowAuditService audit)
{
    internal async Task<WorkflowResult> GetRegisterAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var departments = await database.Departments.AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name)
            .Select(department => new { department.Id, department.Name }).ToArrayAsync(cancellationToken);
        var assignees = await EligibleAssignees(database).AsNoTracking()
            .Where(user => scope.OrganizationWide || scope.DepartmentIds.Contains(user.DepartmentId!.Value))
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Email)
            .Select(user => new { user.Id, user.DisplayName, user.Email, user.DepartmentId }).ToArrayAsync(cancellationToken);
        var obligations = await ReadObligations(database, InScopeObligations(database, scope)).ToArrayAsync(cancellationToken);
        return Success(new { Departments = departments, Assignees = assignees, Obligations = obligations });
    }

    internal async Task<WorkflowResult> GetObligationAsync(RoleScope scope, Guid obligationId,
        CancellationToken cancellationToken)
    {
        var records = InScopeObligations(database, scope)
            .Where(item => item.Id == obligationId);
        var obligation = await ReadObligations(database, records).SingleOrDefaultAsync(cancellationToken);
        return obligation is null ? Missing() : Success(obligation);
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

    internal Task<WorkflowResult> DownloadEvidenceAsync(RoleScope scope, Guid obligationId, Guid taskId, Guid evidenceId,
        CancellationToken cancellationToken)
    {
        var authorizedTasks = from task in database.ComplianceTasks
                              join obligation in InScopeObligations(database, scope)
                                  on task.ObligationId equals obligation.Id
                              where obligation.Id == obligationId && task.Id == taskId
                              select task.Id;
        return EvidenceFiles.DownloadAsync(database.ComplianceEvidence.AsNoTracking()
            .Where(evidence => evidence.Id == evidenceId && evidence.TaskId == taskId && authorizedTasks.Contains(evidence.TaskId)), cancellationToken);
    }

    private static IQueryable<User> EligibleAssignees(CgmsDbContext database) =>
        database.Users.Where(user => user.IsActive && user.PasswordHash != null && user.DepartmentId != null);

    internal async Task<WorkflowResult> CreateObligationAsync(RoleScope scope, CreateObligationRequest request,
        CancellationToken cancellationToken)
    {
        if (!scope.Includes(request.DepartmentId))
        {
            return Denied();
        }

        var title = request.Title?.Trim();
        var description = request.Description?.Trim();
        var source = request.SourceReference?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 250)
        {
            return Invalid("Enter an obligation title of 1 to 250 characters.");
        }

        if (string.IsNullOrEmpty(description) || description.Length > 4_000)
        {
            return Invalid("Enter a description of 1 to 4,000 characters.");
        }

        if (source?.Length > 500)
        {
            return Invalid("Use 500 characters or fewer for the source reference.");
        }

        if (!await database.Departments.AnyAsync(department => department.Id == request.DepartmentId, cancellationToken))
        {
            return Invalid("Choose a valid department.");
        }

        var obligation = new ComplianceObligation
        {
            DepartmentId = request.DepartmentId,
            Title = title,
            Description = description,
            SourceReference = string.IsNullOrEmpty(source) ? null : source
        };
        database.ComplianceObligations.Add(obligation);
        audit.Record(scope, "compliance", "Obligation created", "Obligation", obligation.Id.ToString(),
            new("Title", title), new("Department ID", request.DepartmentId.ToString()));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_ComplianceObligations_Departments_DepartmentId" })
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Created(new ObligationDetails(obligation.Id, obligation.DepartmentId, obligation.Title, obligation.Description,
                obligation.SourceReference, []), obligation.Id.ToString());
    }

    internal async Task<WorkflowResult> AssignTaskAsync(RoleScope scope, Guid obligationId, AssignTaskRequest request,
        CancellationToken cancellationToken)
    {
        var departmentId = await InScopeObligations(database, scope)
            .Where(obligation => obligation.Id == obligationId)
            .Select(obligation => (Guid?)obligation.DepartmentId).SingleOrDefaultAsync(cancellationToken);
        if (departmentId is null)
        {
            return Missing("The obligation is unavailable.");
        }

        if (request.DueDate is not DateOnly dueDate || dueDate == DateOnly.MinValue || dueDate == DateOnly.MaxValue)
        {
            return Invalid("Enter a valid due date.");
        }

        var owner = await EligibleAssignees(database)
            .Where(user => user.Id == request.OwnerId && user.DepartmentId == departmentId)
            .Select(user => new { user.Id, user.DisplayName }).SingleOrDefaultAsync(cancellationToken);
        if (owner is null)
        {
            return Invalid("Choose an active user from the obligation’s department.");
        }

        var task = new ComplianceTask { ObligationId = obligationId, OwnerId = owner.Id, DueDate = dueDate };
        database.ComplianceTasks.Add(task);
        audit.ComplianceTask(scope, "Task assigned", task.Id,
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
            return Conflict("The obligation or user changed. Refresh and try again.");
        }

        return Created(new TaskDetails(task.Id, task.OwnerId, owner.DisplayName, task.DueDate, task.Status, null, []));
    }

    public sealed record CreateObligationRequest(Guid DepartmentId, string? Title, string? Description,
        string? SourceReference);
    public sealed record AssignTaskRequest(Guid OwnerId, DateOnly? DueDate);
    private sealed record ObligationDetails(Guid Id, Guid DepartmentId, string Title, string Description,
        string? SourceReference, List<TaskDetails> Tasks);
    private sealed record TaskDetails(Guid Id, Guid OwnerId, string OwnerName, DateOnly DueDate,
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        string? ProgressNote, List<EvidenceInfo> Evidence);
}
