using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class GrievanceClosureRepository(IWorkflowStore database) : IGrievanceClosureRepository
{
    public Task<GrievanceClosureItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var cases = database.GrievancesInScope(scope).AsNoTracking();
        var queue = from approved in Approved(cases, scope.UserId)
                    join department in database.Query<Department>() on approved.Case.DepartmentId equals department.Id into departments
                    from department in departments.DefaultIfEmpty()
                    orderby approved.Review.ReviewedAt, approved.Case.Reference
                    select new GrievanceClosureItem(approved.Case.Reference, approved.Case.Subject,
                        department == null ? null : department.Name, approved.Review.ReviewedAt,
                        database.Query<GrievanceOutcomePublication>().Any(item => item.GrievanceId == approved.Case.Id));
        return queue.ToArrayAsync(cancellationToken);
    }

    public Task<GrievanceClosureDetail?> FindApprovedCaseAsync(RoleScope scope, string reference,
        CancellationToken cancellationToken)
    {
        var cases = database.FindGrievanceInScope(scope, reference).AsNoTracking();
        var detail = from approved in Approved(cases, scope.UserId)
                     join department in database.Query<Department>() on approved.Case.DepartmentId equals department.Id into departments
                     from department in departments.DefaultIfEmpty()
                     join publication in database.Query<GrievanceOutcomePublication>()
                         on approved.Case.Id equals publication.GrievanceId into publications
                     from publication in publications.DefaultIfEmpty()
                     select new GrievanceClosureDetail(approved.Case.Reference, approved.Case.Subject, approved.Case.Category,
                         department == null ? null : department.Name, approved.Review.Id, approved.Review.ReviewedAt,
                         approved.Proposal.Text, publication == null ? null : new SharedOutcome(publication.Message, publication.SharedAt));
        return detail.SingleOrDefaultAsync(cancellationToken);
    }

    public Task<Guid?> FindCaseIdAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        Approved(database.FindGrievanceInScope(scope, reference), scope.UserId)
            .Select(item => (Guid?)item.Case.Id).SingleOrDefaultAsync(cancellationToken);

    public Task<int> ReservePublicationAsync(RoleScope scope, string reference, Guid reviewId, CancellationToken cancellationToken)
    {
        var cases = database.FindGrievanceInScope(scope, reference);
        var approved = Approved(cases, scope.UserId).Where(item => item.Review.Id == reviewId);
        // The conditional update locks the case row for the caller's publication transaction.
        return database.SetGrievanceStatusAsync(cases.Where(item => item.Status == GrievanceStatus.Resolved &&
                approved.Any(outcome => outcome.Case.Id == item.Id) &&
                !database.Query<GrievanceOutcomePublication>().Any(publication => publication.GrievanceId == item.Id)),
            GrievanceStatus.Resolved, cancellationToken);
    }

    public Task<int> ClosePublishedCaseAsync(RoleScope scope, string reference, Guid caseId, Guid reviewId,
        DateTimeOffset closedAt, CancellationToken cancellationToken)
    {
        var cases = database.FindGrievanceInScope(scope, reference);
        var approved = Approved(cases, scope.UserId).Where(item => item.Review.Id == reviewId);
        var publication = OpenPublication(caseId, reviewId);
        return database.CloseGrievancesAsync(cases.Where(item => item.Status == GrievanceStatus.Resolved &&
            approved.Any(outcome => outcome.Case.Id == item.Id) && publication.Any()), closedAt, cancellationToken);
    }

    public Task<int> MarkPublicationClosedAsync(Guid caseId, Guid reviewId, Guid actorId, CancellationToken cancellationToken) =>
        database.MarkPublicationClosedAsync(OpenPublication(caseId, reviewId), actorId, cancellationToken);

    public void AddPublication(GrievanceOutcomePublication publication) => database.Add(publication);

    private IQueryable<GrievanceOutcomePublication> OpenPublication(Guid caseId, Guid reviewId) =>
        database.Query<GrievanceOutcomePublication>()
            .Where(item => item.GrievanceId == caseId && item.ReviewId == reviewId && item.ClosedById == null);

    private IQueryable<ApprovedOutcome> Approved(IQueryable<Grievance> cases, Guid actorId) =>
        from item in cases
        where item.Status == GrievanceStatus.Resolved
        from proposal in database.Query<GrievanceOutcomeProposal>().Where(proposal => proposal.GrievanceId == item.Id)
            .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id).Take(1)
        join review in database.Query<GrievanceOutcomeReview>() on proposal.Id equals review.ProposalId
        where review.Approved && proposal.ProposedById != actorId
        select new ApprovedOutcome { Case = item, Proposal = proposal, Review = review };

    private sealed class ApprovedOutcome
    {
        public required Grievance Case { get; init; }
        public required GrievanceOutcomeProposal Proposal { get; init; }
        public required GrievanceOutcomeReview Review { get; init; }
    }
}
