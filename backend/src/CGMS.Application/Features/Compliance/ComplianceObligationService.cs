using CGMS.Application.Features.Audit;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Compliance;

public sealed class ComplianceObligationService(IWorkflowStore database, WorkflowAuditService audit)
{
    public async Task<WorkflowResult> GetRegisterAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var departments = await database.Query<Department>().AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name)
            .Select(department => new { department.Id, department.Name }).ToArrayAsync(cancellationToken);
        var ownerGrants = OwnerGrants();
        var assignees = await (from department in database.Query<Department>()
            where scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id)
            from user in ActiveUsers().AsNoTracking()
            where ownerGrants.Any(grant => grant.UserId == user.Id &&
                (grant.DepartmentId == null || grant.DepartmentId == department.Id))
            orderby user.DisplayName, user.Email, department.Id
            select new { user.Id, user.DisplayName, user.Email, DepartmentId = department.Id }).ToArrayAsync(cancellationToken);
        var obligations = await ReadObligations(database, InScopeObligations(database, scope)).ToArrayAsync(cancellationToken);
        return Success(new { Departments = departments, Assignees = assignees, Obligations = obligations });
    }

    public async Task<WorkflowResult> GetObligationAsync(RoleScope scope, Guid obligationId,
        CancellationToken cancellationToken)
    {
        var records = InScopeObligations(database, scope)
            .Where(item => item.Id == obligationId);
        var obligation = await ReadObligations(database, records).SingleOrDefaultAsync(cancellationToken);
        return obligation is null ? Missing() : Success(obligation);
    }

    private static IQueryable<ComplianceObligation> InScopeObligations(IWorkflowStore database, RoleScope scope) =>
        database.Query<ComplianceObligation>().AsNoTracking().InScope(scope);

    private static IQueryable<ObligationDetails> ReadObligations(IWorkflowStore database,
        IQueryable<ComplianceObligation> records) =>
        from obligation in records
        orderby obligation.Title, obligation.Id
        select new ObligationDetails(obligation.Id, obligation.DepartmentId, obligation.Title, obligation.Description,
            obligation.SourceReference,
            (from task in database.Query<ComplianceTask>()
             join owner in database.Query<User>() on task.OwnerId equals owner.Id
             where task.ObligationId == obligation.Id
             orderby task.DueDate, owner.DisplayName, task.Id
             select new TaskDetails(task.Id, owner.Id, owner.DisplayName, task.DueDate, task.Status, task.ProgressNote,
                 (from evidence in database.Query<ComplianceEvidence>()
                  where evidence.TaskId == task.Id
                  orderby evidence.SubmittedAt descending, evidence.Id
                  select new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt)).ToList())).ToList());

    public Task<WorkflowResult> DownloadEvidenceAsync(RoleScope scope, Guid obligationId, Guid taskId, Guid evidenceId,
        CancellationToken cancellationToken)
    {
        var authorizedTasks = from task in database.Query<ComplianceTask>()
                              join obligation in InScopeObligations(database, scope)
                                  on task.ObligationId equals obligation.Id
                              where obligation.Id == obligationId && task.Id == taskId
                              select task.Id;
        return EvidenceFiles.DownloadAsync(database.Query<ComplianceEvidence>().AsNoTracking()
            .Where(evidence => evidence.Id == evidenceId && evidence.TaskId == taskId && authorizedTasks.Contains(evidence.TaskId)), cancellationToken);
    }

    private IQueryable<UserRole> OwnerGrants() =>
        from grant in database.Query<UserRole>()
        join role in database.Query<Role>() on grant.RoleId equals role.Id
        where role.Name == RoleNames.ComplianceOwner
        select grant;

    private IQueryable<User> ActiveUsers() =>
        database.Query<User>().Where(user => user.IsActive && user.PasswordHash != null);

    private IQueryable<User> EligibleOwners(Guid departmentId)
    {
        var grants = OwnerGrants();
        return ActiveUsers().Where(user => grants.Any(grant => grant.UserId == user.Id &&
            (grant.DepartmentId == null || grant.DepartmentId == departmentId)));
    }

    public async Task<WorkflowResult> CreateObligationAsync(RoleScope scope, CreateObligationRequest request,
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

        if (!await database.Query<Department>().AnyAsync(department => department.Id == request.DepartmentId, cancellationToken))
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
        database.Add(obligation);
        audit.Record(scope, "compliance", "Obligation created", "Obligation", obligation.Id.ToString(),
            new("Title", title), new("Department ID", request.DepartmentId.ToString()));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.ObligationDepartment })
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Created(new ObligationDetails(obligation.Id, obligation.DepartmentId, obligation.Title, obligation.Description,
                obligation.SourceReference, []), obligation.Id.ToString());
    }

    public async Task<WorkflowResult> AssignTaskAsync(RoleScope scope, Guid obligationId, AssignTaskRequest request,
        CancellationToken cancellationToken)
    {
        var departmentId = await InScopeObligations(database, scope)
            .Where(obligation => obligation.Id == obligationId)
            .Select(obligation => (Guid?)obligation.DepartmentId).SingleOrDefaultAsync(cancellationToken);
        if (departmentId is null)
        {
            return Missing("The obligation is unavailable.");
        }

        if (request.DueDate is not DateOnly dueDate || dueDate < DateOnly.FromDateTime(DateTime.UtcNow) || dueDate == DateOnly.MaxValue)
        {
            return Invalid("Choose today or a future due date (UTC).");
        }

        var owner = await EligibleOwners(departmentId.Value)
            .Where(user => user.Id == request.OwnerId)
            .Select(user => new { user.Id, user.DisplayName }).SingleOrDefaultAsync(cancellationToken);
        if (owner is null)
        {
            return Invalid("Choose an active Compliance Owner with access to the obligation’s department.");
        }

        var task = new ComplianceTask { ObligationId = obligationId, OwnerId = owner.Id, DueDate = dueDate };
        database.Add(task);
        audit.ComplianceTask(scope, "Task assigned", task.Id,
            new("Obligation ID", obligationId.ToString()), new("Owner", owner.DisplayName),
            new("Owner ID", owner.Id.ToString()), new("Due date", dueDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
            new("Status", "Assigned"));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference })
        {
            return Conflict("The obligation or user changed. Refresh and try again.");
        }

        return Created(new TaskDetails(task.Id, task.OwnerId, owner.DisplayName, task.DueDate, task.Status, null, []));
    }

    public async Task<WorkflowResult> ReassignTaskAsync(RoleScope scope, Guid obligationId, Guid taskId,
        ReassignTaskRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        var tasks = from item in database.Query<ComplianceTask>()
                    join obligation in InScopeObligations(database, scope) on item.ObligationId equals obligation.Id
                    where item.Id == taskId && obligation.Id == obligationId
                    select item;
        var task = await tasks.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (task is null) return Missing("The task is unavailable.");
        if (task.Status == ComplianceTaskStatus.Completed) return Conflict("A completed task cannot be reassigned.");

        var departmentId = await InScopeObligations(database, scope).Where(item => item.Id == obligationId)
            .Select(item => item.DepartmentId).SingleAsync(cancellationToken);
        var eligibleOwners = EligibleOwners(departmentId);
        var owner = await eligibleOwners.SingleOrDefaultAsync(user => user.Id == request.OwnerId, cancellationToken);
        if (owner is null) return Invalid("Choose an active Compliance Owner with access to the obligation’s department.");
        if (task.OwnerId == owner.Id) return Success(new { OwnerId = owner.Id, OwnerName = owner.DisplayName });

        try
        {
            var reassigned = await database.SetComplianceTaskOwnerAsync(tasks.Where(item =>
                item.OwnerId == task.OwnerId && item.Status != ComplianceTaskStatus.Completed &&
                eligibleOwners.Any(user => user.Id == owner.Id)), owner.Id, cancellationToken);
            if (reassigned == 0) return Conflict("The task or owner changed. Refresh and try again.");
            audit.ComplianceTask(scope, "Task reassigned", task.Id,
                new("Owner ID", owner.Id.ToString(), task.OwnerId.ToString()), new("Owner", owner.DisplayName));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { OwnerId = owner.Id, OwnerName = owner.DisplayName });
        }
        catch (PersistenceException exception) when (exception.Error is PersistenceError.MissingReference or PersistenceError.ConcurrentWrite)
        {
            return Conflict("The task or owner changed. Refresh and try again.");
        }
    }

    public sealed record CreateObligationRequest(Guid DepartmentId, string? Title, string? Description,
        string? SourceReference);
    public sealed record AssignTaskRequest(Guid OwnerId, DateOnly? DueDate);
    public sealed record ReassignTaskRequest(Guid OwnerId);
    private sealed record ObligationDetails(Guid Id, Guid DepartmentId, string Title, string Description,
        string? SourceReference, List<TaskDetails> Tasks);
    private sealed record TaskDetails(Guid Id, Guid OwnerId, string OwnerName, DateOnly DueDate,
        [property: JsonConverter(typeof(JsonStringEnumConverter<ComplianceTaskStatus>))] ComplianceTaskStatus Status,
        string? ProgressNote, List<EvidenceInfo> Evidence);
}
