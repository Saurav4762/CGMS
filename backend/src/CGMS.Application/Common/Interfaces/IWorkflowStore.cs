using System.Data;
using CGMS.Domain.Entities;

namespace CGMS.Application.Common.Interfaces;

public interface IWorkflowStore
{
    IQueryable<TEntity> Query<TEntity>() where TEntity : class;
    void Add<TEntity>(TEntity entity) where TEntity : class;
    void Remove<TEntity>(TEntity entity) where TEntity : class;
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<IWorkflowTransaction> BeginTransactionAsync(CancellationToken cancellationToken,
        IsolationLevel isolation = IsolationLevel.ReadCommitted);

    Task<bool> DepartmentNameExistsAsync(string name, CancellationToken cancellationToken);
    Task<int> SetComplianceTaskOwnerAsync(IQueryable<ComplianceTask> tasks, Guid ownerId, CancellationToken cancellationToken);
    Task<int> SetGrievanceStatusAsync(IQueryable<Grievance> cases, GrievanceStatus status, CancellationToken cancellationToken);
    Task<int> CategorizeGrievancesAsync(IQueryable<Grievance> cases, string category, Guid? departmentId,
        CancellationToken cancellationToken);
    Task<int> CloseGrievancesAsync(IQueryable<Grievance> cases, DateTimeOffset closedAt, CancellationToken cancellationToken);
    Task<int> MarkPublicationClosedAsync(IQueryable<GrievanceOutcomePublication> publications, Guid actorId,
        CancellationToken cancellationToken);
}

public interface IWorkflowTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}
