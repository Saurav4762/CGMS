using System.Security.Claims;
using System.Text.Json;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Security;

internal static class WorkflowAudit
{
    private const int PageSize = 25;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static WorkflowAuditEvent Record(CgmsDbContext database, HttpContext context, string workflow,
        string action, string targetType, string reference, params Change[] changes)
    {
        var item = new WorkflowAuditEvent
        {
            ActorId = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!),
            ActorName = context.User.Identity!.Name!,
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

    public static WorkflowAuditEvent Grievance(CgmsDbContext database, HttpContext context, string action,
        string reference, params Change[] changes) =>
        Record(database, context, "grievance", action, "Case", reference.Trim().ToUpperInvariant(), changes);

    public static void ComplianceTask(CgmsDbContext database, HttpContext context, string action, Guid taskId,
        params Change[] changes) => Record(database, context, "compliance", action, "Task", taskId.ToString(), changes);

    public static async Task<IActionResult> ReadAsync(string? workflow, string? reference, long? before,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        if (workflow is not (null or "" or "compliance" or "grievance") || before is <= 0 || reference?.Length > 50)
            return new BadRequestObjectResult(new { Error = "Choose a valid workflow, reference, and page." });

        var query = database.WorkflowAuditEvents.AsNoTracking();
        if (!string.IsNullOrEmpty(workflow)) query = query.Where(item => item.Workflow == workflow);
        if (!string.IsNullOrWhiteSpace(reference))
        {
            var lookup = Guid.TryParse(reference, out var id) ? id.ToString() : reference.Trim().ToUpperInvariant();
            query = query.Where(item => item.Reference == lookup);
        }
        if (before.HasValue) query = query.Where(item => item.Id < before.Value);

        var items = await query.OrderByDescending(item => item.Id).Take(PageSize + 1).ToArrayAsync(cancellationToken);
        return new OkObjectResult(new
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
