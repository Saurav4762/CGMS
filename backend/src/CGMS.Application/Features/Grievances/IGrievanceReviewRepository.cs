using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Grievances;

public interface IGrievanceReviewRepository
{
    Task<GrievanceReviewItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken);
    Task<GrievanceReviewItem?> FindPendingReviewAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<GrievanceReviewDetail?> ReadCurrentDetailAsync(RoleScope scope, string reference, GrievanceReviewItem review,
        CancellationToken cancellationToken);
    Task<bool> CaseExistsAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<int> SetStatusForCurrentProposalAsync(RoleScope scope, string reference, Guid proposalId, GrievanceStatus status,
        CancellationToken cancellationToken);
    void AddReview(GrievanceOutcomeReview review);
}

public sealed record GrievanceReviewItem(string Reference, string Subject, string? Category, string? Department,
    Guid ProposalId, string Officer, DateTimeOffset SubmittedAt);
public sealed record GrievanceReviewDetail(GrievanceReviewItem Case, string Description, string Proposal,
    GrievanceReviewNote[] Notes, DateTimeOffset CaseSubmittedAt);
public sealed record GrievanceReviewNote(Guid Id, string Text, DateTimeOffset CreatedAt, string Author);
