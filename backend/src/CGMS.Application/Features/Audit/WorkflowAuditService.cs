using System.Text.Json;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Features.Compliance;
using CGMS.Application.Features.Grievances;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Audit;

public sealed class WorkflowAuditService(IWorkflowStore database)
{
    private const int PageSize = 25;
    internal const string PlatformWorkflow = "platform";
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

    public Task<WorkflowResult> ReadForRoleAsync(string role, RoleScope scope, long? before, CancellationToken cancellationToken)
    {
        var events = database.Query<WorkflowAuditEvent>().AsNoTracking();
        var cases = database.Query<Grievance>();
        var obligations = database.Query<ComplianceObligation>().InScope(scope);
        var query = role switch
        {
            RoleNames.SuperAdmin => events.Where(item => item.Workflow == PlatformWorkflow),
            RoleNames.CaseOfficer => GrievanceEvents(events, GrievanceCaseService.AssignedCases(database, scope)),
            RoleNames.GrievanceReviewer => GrievanceEvents(events, cases.Where(item =>
                (scope.OrganizationWide || (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value))) &&
                database.Query<GrievanceOutcomeProposal>().Where(proposal => proposal.GrievanceId == item.Id)
                    .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id)
                    .Take(1).Any(proposal => proposal.ProposedById != scope.UserId))),
            RoleNames.Filer => GrievanceEvents(events, GrievanceSubmissionService.OwnCases(database, scope.UserId, false))
                .Where(item => item.Action == "Grievance submitted" || item.Action == "Grievance acknowledged" ||
                    item.Action == "Outcome shared" || item.Action == "Grievance closed" || item.Action == "Grievance cancelled"),
            RoleNames.ComplianceOwner => TaskEvents(events, ComplianceTaskService.OwnedTasks(database, scope)),
            RoleNames.ComplianceManager => TaskEvents(events, database.Query<ComplianceTask>()
                .Where(task => obligations.Any(obligation => obligation.Id == task.ObligationId)))
                .Concat(events.Where(item => item.Workflow == "compliance" && item.TargetType == "Obligation" &&
                    obligations.Select(obligation => obligation.Id.ToString()).Contains(item.Reference))),
            _ => null
        };
        return query is null ? Task.FromResult(Denied()) :
            ReadPageAsync(query, before, cancellationToken, publicHistory: role == RoleNames.Filer);
    }

    private static IQueryable<WorkflowAuditEvent> GrievanceEvents(IQueryable<WorkflowAuditEvent> events, IQueryable<Grievance> cases) =>
        events.Where(item => item.Workflow == "grievance" && item.TargetType == "Case" &&
            cases.Select(grievance => grievance.Reference).Contains(item.Reference));

    private static IQueryable<WorkflowAuditEvent> TaskEvents(IQueryable<WorkflowAuditEvent> events, IQueryable<ComplianceTask> tasks) =>
        events.Where(item => item.Workflow == "compliance" && item.TargetType == "Task" &&
            tasks.Select(task => task.Id.ToString()).Contains(item.Reference));

    public async Task<WorkflowResult> ReadAsync(string? workflow, string? reference, long? before,
        CancellationToken cancellationToken, bool latest = false, string? status = null, RoleScope? grievanceScope = null)
    {
        if (workflow is not (null or "" or "compliance" or "grievance" or "administration") || before is <= 0 || reference?.Length > 50)
            return Invalid("Choose a valid workflow, reference, and page.");

        var query = database.Query<WorkflowAuditEvent>().AsNoTracking().Where(item => item.Workflow != PlatformWorkflow);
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
        return await ReadPageAsync(query, before, cancellationToken, latest);
    }

    private async Task<WorkflowResult> ReadPageAsync(IQueryable<WorkflowAuditEvent> query, long? before,
        CancellationToken cancellationToken, bool latest = false, bool publicHistory = false)
    {
        if (before is <= 0) return Invalid("Choose a valid page.");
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
                item.Id, ActorId = publicHistory ? (Guid?)null : item.ActorId,
                ActorName = publicHistory ? "CGMS" : item.ActorName, item.OccurredAt, item.Workflow, item.Action, item.TargetType,
                item.Reference, Stage = stages.GetValueOrDefault(item.Reference),
                Changes = publicHistory ? [] : JsonSerializer.Deserialize<Change[]>(item.Changes, JsonOptions) ?? []
            }),
            NextBefore = items.Length > PageSize ? items[PageSize - 1].Id : (long?)null
        });
    }

    internal sealed record Change(string Field, string? NewValue, string? PreviousValue = null);
}
