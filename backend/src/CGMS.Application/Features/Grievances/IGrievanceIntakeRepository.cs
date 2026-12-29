using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Grievances;

public interface IGrievanceIntakeRepository
{
    Task<GrievanceIntakeQueue> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken);
    Task<GrievanceIntakeDetail?> GetCaseAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<int> AcknowledgeSubmittedAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<bool> CancelAsync(RoleScope scope, IntakeAssignmentCase item, string reason, CancellationToken cancellationToken);
    Task<GrievanceStatus?> GetStatusAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<bool> CaseExistsAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<bool> DepartmentExistsAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<GrievanceCategoryOption?> FindActiveCategoryAsync(string normalizedName, CancellationToken cancellationToken);
    Task<int> UpdatePendingCategoryAsync(RoleScope scope, string reference, GrievanceCategoryOption category, Guid? departmentId,
        string? previousCategory, Guid? previousDepartmentId, CancellationToken cancellationToken);
    Task<IntakeAssignmentCase?> FindCaseForAssignmentAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<IntakeAssignee?> FindEligibleAssigneeAsync(Guid officerId, Guid? departmentId, CancellationToken cancellationToken);
    Task<int> MarkAcknowledgedCaseAssignedAsync(RoleScope scope, string reference, Guid officerId, Guid? departmentId,
        CancellationToken cancellationToken);
    Task<Guid?> ReplaceAsync(RoleScope scope, IntakeAssignmentCase item, Guid assignmentId, Guid officerId, CancellationToken token);
    void AddAssignment(GrievanceAssignment assignment);
}

public sealed record GrievanceIntakeQueue(IntakeSummary[] Cases, IntakeDepartment[] Departments, bool AllowsUnassigned,
    GrievanceCategoryOption[] Categories);
public sealed record GrievanceCategoryOption(Guid Id, string Name, Guid? DepartmentId);
public sealed record GrievanceIntakeDetail(IntakeSummary Case, string Description, IntakeOfficer[] Officers, bool CategoryReviewed,
    Guid? AssignmentId, bool CanCancel, string? CancellationReason);
public sealed record IntakeSummary(string Reference, string Subject, string? Category, Guid? DepartmentId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<GrievanceStatus>))] GrievanceStatus Status,
    DateTimeOffset SubmittedAt);
public sealed record IntakeDepartment(Guid Id, string Name);
public sealed record IntakeOfficer(Guid Id, string DisplayName, string Email);
public sealed record IntakeAssignmentCase(Guid Id, GrievanceStatus Status, Guid? DepartmentId);
public sealed record IntakeAssignee(Guid Id, string DisplayName);
