using CGMS.Application.Features.Audit;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceClosureService(IGrievanceClosureRepository closures, IWorkflowStore database, WorkflowAuditService audit)
{
    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken) =>
        Success(await closures.GetQueueAsync(scope, cancellationToken));

    public async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var result = await closures.FindApprovedCaseAsync(scope, reference, cancellationToken);
        return result is null ? Unavailable() : Success(result);
    }

    public async Task<WorkflowResult> ShareAsync(RoleScope scope, string reference, ShareRequest request,
        CancellationToken cancellationToken)
    {
        var message = request.Message?.Trim();
        if (request.ReviewId == Guid.Empty || string.IsNullOrEmpty(message) || message.Length > 4000 || message.Contains('\0'))
            return Invalid("Enter a filer-facing outcome of 1 to 4,000 characters.");

        var caseId = await closures.FindCaseIdAsync(scope, reference, cancellationToken);
        if (caseId is null) return Unavailable();

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await closures.ReservePublicationAsync(scope, reference, request.ReviewId, cancellationToken);
            if (updated == 0) return Changed();

            var sharedAt = DateTimeOffset.UtcNow;
            closures.AddPublication(new GrievanceOutcomePublication
            {
                GrievanceId = caseId.Value, ReviewId = request.ReviewId,
                SharedById = scope.UserId, Message = message, SharedAt = sharedAt
            });
            audit.Grievance(scope, "Outcome shared", reference,
                new WorkflowAuditService.Change("Publication", "Shared with filer"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new SharedOutcome(message, sharedAt));
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.OutcomePublication })
        {
            return Changed();
        }
    }

    public async Task<WorkflowResult> CloseAsync(RoleScope scope, string reference, CloseRequest request,
        CancellationToken cancellationToken)
    {
        var caseId = await closures.FindCaseIdAsync(scope, reference, cancellationToken);
        if (caseId is null) return Unavailable();

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        var closedAt = DateTimeOffset.UtcNow;
        var updated = await closures.ClosePublishedCaseAsync(scope, reference, caseId.Value, request.ReviewId, closedAt,
            cancellationToken);
        if (updated == 0) return Changed();

        var recorded = await closures.MarkPublicationClosedAsync(caseId.Value, request.ReviewId, scope.UserId,
            cancellationToken);
        if (recorded == 0) return Changed();

        audit.Grievance(scope, "Grievance closed", reference,
            new WorkflowAuditService.Change("Status", "Closed", "Resolved"));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Success(new { Status = "Closed", ClosedAt = closedAt });
    }

    private WorkflowResult Unavailable() =>
        Missing("This grievance is unavailable for closure.");

    private WorkflowResult Changed() =>
        Conflict("Share the current approved outcome before closing. If the case has changed, refresh the closure queue.");

    public sealed record ShareRequest(Guid ReviewId, string? Message);
    public sealed record CloseRequest(Guid ReviewId);
}
