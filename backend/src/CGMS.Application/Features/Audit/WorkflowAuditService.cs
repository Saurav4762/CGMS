using System.Text.Json;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Audit;

public sealed class WorkflowAuditService(IWorkflowStore database)
{
    private const int PageSize = 25;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal WorkflowAuditEvent Record(RoleScope scope, string workflow,
        string action, string targetType, string reference, params Change[] changes)
    {
        var item = new WorkflowAuditEvent
        {
            ActorId = scope.UserId,
            ActorName = scope.DisplayName,
            OccurredAt = DateTimeOffset.UtcNow,
            Workflow = workflow,
            Action = action,
            TargetType = targetType,
            Reference = reference,
            Changes = JsonSerializer.Serialize(changes, JsonOptions)
        };
        database.Add(item);
        return item;
    }

    internal WorkflowAuditEvent Grievance(RoleScope scope, string action,
        string reference, params Change[] changes) =>
        Record(scope, "grievance", action, "Case", reference.Trim().ToUpperInvariant(), changes);

    internal void ComplianceTask(RoleScope scope, string action, Guid taskId,
        params Change[] changes) => Record(scope, "compliance", action, "Task", taskId.ToString(), changes);

    public async Task<WorkflowResult> ReadAsync(string? workflow, string? reference, long? before,
        CancellationToken cancellationToken, bool latest = false, string? status = null, RoleScope? grievanceScope = null)
    {
        if (workflow is not (null or "" or "compliance" or "grievance" or "administration") || before is <= 0 || reference?.Length > 50)
            return Invalid("Choose a valid workflow, reference, and page.");

        var query = database.Query<WorkflowAuditEvent>().AsNoTracking();
        if (grievanceScope is { OrganizationWide: false } scope)
        {
            var visibleCases = database.Query<Grievance>().Where(item => item.DepartmentId.HasValue &&
                scope.DepartmentIds.Contains(item.DepartmentId.Value)).Select(item => item.Reference);
            query = query.Where(item => item.Workflow == "grievance" && item.TargetType == "Case" && visibleCases.Contains(item.Reference));
        }
        if (!string.IsNullOrEmpty(workflow)) query = query.Where(item => item.Workflow == workflow);
        if (!string.IsNullOrWhiteSpace(reference))
        {
            var lookup = Guid.TryParse(reference, out var id) ? id.ToString() : reference.Trim().ToUpperInvariant();
            query = query.Where(item => item.Reference == lookup);
        }
        if (!string.IsNullOrEmpty(status))
        {
            if (!latest) return Invalid("Choose a status in the current stage view.");
            if (workflow == "grievance" && Enum.TryParse<GrievanceStatus>(status, out var stage) && Enum.GetName(stage) == status)
            {
                var cases = database.Query<Grievance>().Where(item => item.Status == stage).Select(item => item.Reference);
                query = query.Where(item => item.TargetType == "Case" && cases.Contains(item.Reference));
            }
            else if (workflow == "compliance" && status == "ObligationCreated")
            {
                query = query.Where(item => item.TargetType == "Obligation" && item.Action == "Obligation created");
            }
            else if (workflow == "compliance" && Enum.TryParse<ComplianceTaskStatus>(status, out var taskStage)
                && Enum.GetName(taskStage) == status)
            {
                var matchingTasks = database.Query<ComplianceTask>().Where(task => task.Status == taskStage)
                    .Select(task => task.Id.ToString());
                query = query.Where(item => item.TargetType == "Task" && matchingTasks.Contains(item.Reference));
            }
            else return Invalid("Choose a status that belongs to the selected workflow.");
        }

        if (latest)
        {
            // Group before applying the cursor so earlier events cannot reappear on later pages.
            var newest = query.GroupBy(item => new { item.Workflow, item.TargetType, item.Reference })
                .Select(group => group.Max(item => item.Id));
            query = query.Where(item => newest.Contains(item.Id));
        }
        if (before.HasValue) query = query.Where(item => item.Id < before.Value);

        var items = await query.OrderByDescending(item => item.Id).Take(PageSize + 1).ToArrayAsync(cancellationToken);
        var references = items.Select(item => item.Reference).ToArray();
        var stages = new Dictionary<string, string>();
        if (latest && items.Any(item => item.TargetType == "Case"))
            stages = await database.Query<Grievance>().AsNoTracking()
                .Where(item => references.Contains(item.Reference))
                .ToDictionaryAsync(item => item.Reference, item => item.Status.ToString(), cancellationToken);

        if (latest && items.Any(item => item.TargetType == "Task"))
        {
            var ids = items.Where(item => item.TargetType == "Task" && Guid.TryParse(item.Reference, out _))
                .Select(item => Guid.Parse(item.Reference)).ToArray();
            var tasks = await database.Query<ComplianceTask>().AsNoTracking()
                .Where(task => ids.Contains(task.Id)).Select(task => new { task.Id, task.Status })
                .ToArrayAsync(cancellationToken);
            foreach (var task in tasks) stages[task.Id.ToString()] = task.Status.ToString();
        }

        return Success(new
        {
            Events = items.Take(PageSize).Select(item => new
            {
                item.Id, item.ActorId, item.ActorName, item.OccurredAt, item.Workflow, item.Action, item.TargetType,
                item.Reference, Stage = stages.GetValueOrDefault(item.Reference),
                Changes = JsonSerializer.Deserialize<Change[]>(item.Changes, JsonOptions)
            }),
            NextBefore = items.Length > PageSize ? items[PageSize - 1].Id : (long?)null
        });
    }

    internal sealed record Change(string Field, string? NewValue, string? PreviousValue = null);
}
