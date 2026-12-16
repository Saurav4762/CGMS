using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Compliance;

public interface IComplianceReviewRepository
{
    Task<ComplianceReviewQueueItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken);
    Task<ComplianceTask?> FindTaskForReviewAsync(RoleScope scope, Guid taskId, CancellationToken cancellationToken);
    Task<Guid?> GetLatestEvidenceIdAsync(Guid taskId, CancellationToken cancellationToken);
    void AddReview(ComplianceReview review);
}

public sealed record ComplianceReviewQueueItem(Guid TaskId, Guid ObligationId, string Title, string Description,
    string? SourceReference, string DepartmentName, string OwnerName, DateOnly DueDate, string? ProgressNote,
    EvidenceInfo Evidence);
