using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class GrievanceReviewRepository(IWorkflowStore database) : IGrievanceReviewRepository
{
    public Task<GrievanceReviewItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken) =>
        Pending(database.GrievancesInScope(scope).AsNoTracking()).ToArrayAsync(cancellationToken);

    public Task<GrievanceReviewItem?> FindPendingReviewAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        Pending(database.FindGrievanceInScope(scope, reference).AsNoTracking()).SingleOrDefaultAsync(cancellationToken);

    public async Task<GrievanceReviewDetail?> ReadCurrentDetailAsync(RoleScope scope, string reference,
        GrievanceReviewItem review, CancellationToken cancellationToken)
    {
        var current = AwaitingReviewFor(database.FindGrievanceInScope(scope, reference).AsNoTracking(), review.ProposalId);
        var detail = await (from item in current
                            join proposal in database.Query<GrievanceOutcomeProposal>() on item.Id equals proposal.GrievanceId
                            where proposal.Id == review.ProposalId
                            select new { item.Description, item.SubmittedAt, Proposal = proposal.Text }).SingleOrDefaultAsync(cancellationToken);
        if (detail is null) return null;

        var notes = await (from note in database.Query<GrievanceInvestigationNote>()
                           join item in current on note.GrievanceId equals item.Id
                           join author in database.Query<User>() on note.AuthorId equals author.Id
                           orderby note.CreatedAt descending, note.Id descending
                           select new GrievanceReviewNote(note.Id, note.Text, note.CreatedAt, author.DisplayName))
            .ToArrayAsync(cancellationToken);
        return new(review, detail.Description, detail.Proposal, notes, detail.SubmittedAt);
    }

    public Task<bool> CaseExistsAsync(RoleScope scope, string reference, CancellationToken cancellationToken) =>
        database.FindGrievanceInScope(scope, reference).AnyAsync(cancellationToken);

    public Task<int> SetStatusForCurrentProposalAsync(RoleScope scope, string reference, Guid proposalId,
        GrievanceStatus status, CancellationToken cancellationToken) => database.SetGrievanceStatusAsync(
        AwaitingReviewFor(database.FindGrievanceInScope(scope, reference), proposalId), status, cancellationToken);

    public void AddReview(GrievanceOutcomeReview review) => database.Add(review);

    private IQueryable<GrievanceReviewItem> Pending(IQueryable<Grievance> cases) =>
        from item in cases
        where item.Status == GrievanceStatus.AwaitingReview
        from proposal in database.Query<GrievanceOutcomeProposal>().Where(proposal => proposal.GrievanceId == item.Id)
            .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id).Take(1)
        join officer in database.Query<User>() on proposal.ProposedById equals officer.Id
        join department in database.Query<Department>() on item.DepartmentId equals department.Id into departments
        from department in departments.DefaultIfEmpty()
        orderby proposal.SubmittedAt, item.Reference
        select new GrievanceReviewItem(item.Reference, item.Subject, item.Category, department == null ? null : department.Name,
            proposal.Id, officer.DisplayName, proposal.SubmittedAt);

    private IQueryable<Grievance> AwaitingReviewFor(IQueryable<Grievance> cases, Guid proposalId) =>
        cases.Where(item => item.Status == GrievanceStatus.AwaitingReview &&
            database.Query<GrievanceOutcomeProposal>().Where(proposal => proposal.GrievanceId == item.Id)
                .OrderByDescending(proposal => proposal.SubmittedAt).ThenByDescending(proposal => proposal.Id)
                .Select(proposal => proposal.Id).FirstOrDefault() == proposalId);
}
