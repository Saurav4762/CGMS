using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Deadlines;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Grievances;

public sealed class GrievanceIntakeService(IGrievanceIntakeRepository intake, IWorkflowStore database, WorkflowAuditService audit,
    WorkflowDeadlineService deadlines)
{
    public async Task<WorkflowResult> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken) =>
        Success(await intake.GetQueueAsync(scope, cancellationToken));

    public Task<WorkflowResult> GetAuditLogAsync(RoleScope scope, long? before, CancellationToken cancellationToken) =>
        audit.ReadAsync("grievance", null, before, cancellationToken, grievanceScope: scope);

    public async Task<WorkflowResult> GetCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var item = await intake.GetCaseAsync(scope, reference, cancellationToken);
        if (item is null) return CaseUnavailable();
        var targets = await deadlines.GetGrievanceTargetsAsync(item.Case.SubmittedAt, cancellationToken);
        return Success(new { item.Case, item.Description, item.Officers, item.CategoryReviewed, item.AssignmentId,
            item.CanCancel, item.CancellationReason, Targets = targets });
    }

    public async Task<WorkflowResult> CancelAsync(RoleScope scope, string reference, string? reason, CancellationToken cancellationToken)
    {
        var trimmed = reason?.Trim();
        if (trimmed is not { Length: > 0 and <= 2000 } || trimmed.Contains('\0'))
            return Invalid("Enter a cancellation reason of 1 to 2,000 characters.");
        var item = await intake.FindCaseForAssignmentAsync(scope, reference, cancellationToken);
        if (item is null) return CaseUnavailable();

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        if (!await intake.CancelAsync(scope, item, trimmed, cancellationToken))
            return Conflict("Only grievances still in intake or investigation can be cancelled. Refresh the case.");
        audit.Grievance(scope, "Grievance cancelled", reference,
            new("Status", "Cancelled", item.Status.ToString()), new("Cancellation reason", trimmed));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Success(new { Status = "Cancelled" });
    }

    public async Task<WorkflowResult> GetHistoryAsync(RoleScope scope, string reference, long? before, CancellationToken cancellationToken)
    {
        if (!await intake.CaseExistsAsync(scope, reference, cancellationToken)) return CaseUnavailable();
        return await audit.ReadAsync("grievance", reference, before, cancellationToken, grievanceScope: scope);
    }

    public async Task<WorkflowResult> AcknowledgeAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        var updated = await intake.AcknowledgeSubmittedAsync(scope, reference, cancellationToken);
        if (updated > 0)
        {
            audit.Grievance(scope, "Grievance acknowledged", reference,
                new WorkflowAuditService.Change("Status", "Acknowledged", "Submitted"));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { Status = "Acknowledged" });
        }

        var current = await intake.GetStatusAsync(scope, reference, cancellationToken);
        return current switch
        {
            null => CaseUnavailable(),
            GrievanceStatus.Acknowledged => Success(new { Status = "Acknowledged" }),
            _ => CaseChanged()
        };
    }

    public async Task<WorkflowResult> CategorizeAsync(RoleScope scope, string reference, CategorizeRequest request,
        CancellationToken cancellationToken)
    {
        if (!await intake.CaseExistsAsync(scope, reference, cancellationToken))
        {
            return CaseUnavailable();
        }

        var requestedCategory = request.Category?.Trim();
        if (string.IsNullOrEmpty(requestedCategory) || requestedCategory.Length > 100 || requestedCategory.Contains('\0'))
        {
            return Invalid("Choose an active grievance category.");
        }

        if (request.DepartmentId is Guid departmentId)
        {
            if (!scope.Includes(departmentId)) return Denied();
            if (!await intake.DepartmentExistsAsync(departmentId, cancellationToken))
            {
                return Invalid("Choose a valid department.");
            }
        }
        else if (!scope.OrganizationWide)
        {
            return Denied();
        }

        var category = await intake.FindActiveCategoryAsync(GrievanceCategory.NormalizeName(requestedCategory), cancellationToken);
        if (category is null) return Invalid("Choose an active grievance category. Refresh the queue if the list changed.");

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await intake.UpdatePendingCategoryAsync(scope, reference, category, request.DepartmentId,
                request.PreviousCategory, request.PreviousDepartmentId, cancellationToken);
            if (updated == 0) return CaseChanged();

            List<WorkflowAuditService.Change> changes = [];
            if (request.PreviousCategory != category.Name)
                changes.Add(new("Category", category.Name, request.PreviousCategory));
            if (request.PreviousDepartmentId != request.DepartmentId)
                changes.Add(new("Department ID", request.DepartmentId?.ToString() ?? "Unassigned",
                    request.PreviousDepartmentId?.ToString() ?? "Unassigned"));
            if (changes.Count == 0)
                audit.Grievance(scope, "Category confirmed", reference, new WorkflowAuditService.Change("Category", category.Name));
            else
                audit.Grievance(scope, "Grievance categorized", reference, [.. changes]);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { Category = category.Name, request.DepartmentId });
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.GrievanceDepartment })
        {
            return CaseChanged();
        }
    }

    public async Task<WorkflowResult> AssignAsync(RoleScope scope, string reference, AssignRequest request,
        CancellationToken cancellationToken)
    {
        var selected = await intake.FindCaseForAssignmentAsync(scope, reference, cancellationToken);
        if (selected is null)
        {
            return CaseUnavailable();
        }

        var replacing = selected.Status is GrievanceStatus.Assigned or GrievanceStatus.Investigating;
        if ((!replacing && selected.Status != GrievanceStatus.Acknowledged) ||
            replacing != request.AssignmentId.HasValue || selected.DepartmentId != request.DepartmentId)
        {
            return CaseChanged();
        }

        var officer = await intake.FindEligibleAssigneeAsync(request.OfficerId, selected.DepartmentId, cancellationToken);
        if (officer is null)
        {
            return Invalid("Choose an active Case Officer with access to this department.");
        }

        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        try
        {
            Guid? previous = null;
            if (request.AssignmentId is Guid current)
            {
                previous = await intake.ReplaceAsync(scope, selected, current, officer.Id, cancellationToken);
                if (previous is null) return CaseChanged();
            }
            else if (await intake.MarkAcknowledgedCaseAssignedAsync(scope, reference, officer.Id,
                selected.DepartmentId, cancellationToken) == 0)
            {
                var currentCase = await intake.GetCaseAsync(scope, reference, cancellationToken);
                if (currentCase is { CategoryReviewed: false, Case.Status: GrievanceStatus.Acknowledged })
                    return Conflict("Confirm the category before assigning an officer.");
                return CaseChanged();
            }
            var status = replacing ? selected.Status.ToString() : "Assigned";

            var assignment = new GrievanceAssignment
            {
                GrievanceId = selected.Id,
                AssigneeId = officer.Id,
                AssignedById = scope.UserId,
                Kind = GrievanceAssignmentKind.CaseOfficer
            };
            intake.AddAssignment(assignment);
            audit.Grievance(scope, replacing ? "Case officer reassigned" : "Case officer assigned", reference,
                new("Case officer", officer.DisplayName), new("Officer ID", officer.Id.ToString(), previous?.ToString()),
                new("Status", status, selected.Status.ToString()));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Success(new { OfficerName = officer.DisplayName, Status = status });
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate or PersistenceError.MissingReference })
        {
            return CaseChanged();
        }
    }

    private WorkflowResult CaseUnavailable() =>
        Missing("This case is unavailable in your intake queue.");

    private WorkflowResult CaseChanged() =>
        Conflict("The case or officer changed. Refresh the queue and try again.");

    public sealed record CategorizeRequest(string? Category, [property: JsonRequired] Guid? DepartmentId,
        [property: JsonRequired] Guid? PreviousDepartmentId, [property: JsonRequired] string? PreviousCategory);
    public sealed record AssignRequest(Guid OfficerId, [property: JsonRequired] Guid? DepartmentId, Guid? AssignmentId = null);
}
