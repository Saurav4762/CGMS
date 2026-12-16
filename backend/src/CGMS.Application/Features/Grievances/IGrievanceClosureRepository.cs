using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Grievances;

public interface IGrievanceClosureRepository
{
    Task<GrievanceClosureItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken);
    Task<GrievanceClosureDetail?> FindApprovedCaseAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<Guid?> FindCaseIdAsync(RoleScope scope, string reference, CancellationToken cancellationToken);
    Task<int> ReservePublicationAsync(RoleScope scope, string reference, Guid reviewId, CancellationToken cancellationToken);
    Task<int> ClosePublishedCaseAsync(RoleScope scope, string reference, Guid caseId, Guid reviewId,
        DateTimeOffset closedAt, CancellationToken cancellationToken);
    Task<int> MarkPublicationClosedAsync(Guid caseId, Guid reviewId, Guid actorId, CancellationToken cancellationToken);
    void AddPublication(GrievanceOutcomePublication publication);
}

public sealed record GrievanceClosureItem(string Reference, string Subject, string? Department, DateTimeOffset ApprovedAt,
    bool Shared);
public sealed record GrievanceClosureDetail(string Reference, string Subject, string? Category, string? Department,
    Guid ReviewId, DateTimeOffset ApprovedAt, string ApprovedProposal, SharedOutcome? Publication);
public sealed record SharedOutcome(string Message, DateTimeOffset SharedAt);
