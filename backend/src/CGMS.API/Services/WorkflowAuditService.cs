using System.Text.Json;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static CGMS.API.Services.WorkflowResult;

namespace CGMS.API.Services;

public sealed class WorkflowAuditService(CgmsDbContext database)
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
        database.WorkflowAuditEvents.Add(item);
        return item;
    }

    internal WorkflowAuditEvent Grievance(RoleScope scope, string action,
        string reference, params Change[] changes) =>
        Record(scope, "grievance", action, "Case", reference.Trim().ToUpperInvariant(), changes);

    internal void ComplianceTask(RoleScope scope, string action, Guid taskId,
        params Change[] changes) => Record(scope, "compliance", action, "Task", taskId.ToString(), changes);

    internal async Task<WorkflowResult> ReadAsync(string? workflow, string? reference, long? before,
        CancellationToken cancellationToken)
    {
        if (workflow is not (null or "" or "compliance" or "grievance") || before is <= 0 || reference?.Length > 50)
            return Invalid("Choose a valid workflow, reference, and page.");

        var query = database.WorkflowAuditEvents.AsNoTracking();
        if (!string.IsNullOrEmpty(workflow)) query = query.Where(item => item.Workflow == workflow);
        if (!string.IsNullOrWhiteSpace(reference))
        {
            var lookup = Guid.TryParse(reference, out var id) ? id.ToString() : reference.Trim().ToUpperInvariant();
            query = query.Where(item => item.Reference == lookup);
        }
        if (before.HasValue) query = query.Where(item => item.Id < before.Value);

        var items = await query.OrderByDescending(item => item.Id).Take(PageSize + 1).ToArrayAsync(cancellationToken);
        return Success(new
        {
            Events = items.Take(PageSize).Select(item => new
            {
                item.Id, item.ActorId, item.ActorName, item.OccurredAt, item.Workflow, item.Action, item.TargetType,
                item.Reference, Changes = JsonSerializer.Deserialize<Change[]>(item.Changes, JsonOptions)
            }),
            NextBefore = items.Length > PageSize ? items[PageSize - 1].Id : (long?)null
        });
    }

    internal sealed record Change(string Field, string? NewValue, string? PreviousValue = null);
}
