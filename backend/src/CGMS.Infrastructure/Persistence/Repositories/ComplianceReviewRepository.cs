using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Compliance;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class ComplianceReviewRepository(IWorkflowStore database) : IComplianceReviewRepository
{
    public Task<ComplianceReviewQueueItem[]> GetQueueAsync(RoleScope scope, CancellationToken cancellationToken)
    {
        var queue = from task in InScopeTasks(scope).AsNoTracking()
                    where task.Status == ComplianceTaskStatus.AwaitingReview
                    join owner in database.Query<User>() on task.OwnerId equals owner.Id
                    join obligation in database.Query<ComplianceObligation>() on task.ObligationId equals obligation.Id
                    join department in database.Query<Department>() on obligation.DepartmentId equals department.Id
                    from evidence in database.Query<ComplianceEvidence>().Where(item => item.TaskId == task.Id)
                        .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id).Take(1)
                    orderby evidence.SubmittedAt, evidence.Id
                    select new ComplianceReviewQueueItem(task.Id, obligation.Id, obligation.Title, obligation.Description,
                        obligation.SourceReference, department.Name, owner.DisplayName, task.DueDate, task.ProgressNote,
                        new EvidenceInfo(evidence.Id, evidence.FileName, evidence.Note, evidence.SubmittedAt));
        return queue.ToArrayAsync(cancellationToken);
    }

    public Task<ComplianceTask?> FindTaskForReviewAsync(RoleScope scope, Guid taskId, CancellationToken cancellationToken) =>
        InScopeTasks(scope).AsTracking().SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);

    public Task<Guid?> GetLatestEvidenceIdAsync(Guid taskId, CancellationToken cancellationToken) =>
        database.Query<ComplianceEvidence>().Where(item => item.TaskId == taskId)
            .OrderByDescending(item => item.SubmittedAt).ThenByDescending(item => item.Id)
            .Select(item => (Guid?)item.Id).FirstOrDefaultAsync(cancellationToken);

    public void AddReview(ComplianceReview review) => database.Add(review);

    private IQueryable<ComplianceTask> InScopeTasks(RoleScope scope) =>
        from task in database.Query<ComplianceTask>()
        join obligation in database.Query<ComplianceObligation>().AsNoTracking().InScope(scope)
            on task.ObligationId equals obligation.Id
        select task;
}
