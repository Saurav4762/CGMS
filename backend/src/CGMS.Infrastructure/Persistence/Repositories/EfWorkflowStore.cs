using System.Data;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class EfWorkflowStore(CgmsDbContext database) : IWorkflowStore
{
    public IQueryable<TEntity> Query<TEntity>() where TEntity : class => database.Set<TEntity>();

    public void Add<TEntity>(TEntity entity) where TEntity : class => database.Set<TEntity>().Add(entity);
    public void Remove<TEntity>(TEntity entity) where TEntity : class => database.Set<TEntity>().Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(() => database.SaveChangesAsync(cancellationToken));

    public async Task<IWorkflowTransaction> BeginTransactionAsync(CancellationToken cancellationToken, IsolationLevel isolation) =>
        new WorkflowTransaction(await database.Database.BeginTransactionAsync(isolation, cancellationToken));

    public Task<bool> DepartmentNameExistsAsync(string name, CancellationToken cancellationToken)
    {
        var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        return ExecuteAsync(() => database.Departments.AnyAsync(
            department => EF.Functions.ILike(department.Name, pattern, @"\"), cancellationToken));
    }

    public Task<int> SetComplianceTaskOwnerAsync(IQueryable<ComplianceTask> tasks, Guid ownerId,
        CancellationToken cancellationToken) => ExecuteAsync(() =>
        tasks.ExecuteUpdateAsync(setters => setters.SetProperty(task => task.OwnerId, ownerId), cancellationToken));

    public Task<int> SetGrievanceStatusAsync(IQueryable<Grievance> cases, GrievanceStatus status,
        CancellationToken cancellationToken) => ExecuteAsync(() =>
        cases.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, status), cancellationToken));

    public Task<int> CategorizeGrievancesAsync(IQueryable<Grievance> cases, string category, Guid? departmentId,
        CancellationToken cancellationToken) => ExecuteAsync(() =>
        cases.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Category, category)
            .SetProperty(item => item.DepartmentId, departmentId), cancellationToken));

    public Task<int> CloseGrievancesAsync(IQueryable<Grievance> cases, DateTimeOffset closedAt,
        CancellationToken cancellationToken) => ExecuteAsync(() =>
        cases.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, GrievanceStatus.Closed)
            .SetProperty(item => item.ClosedAt, closedAt), cancellationToken));

    public Task<int> MarkPublicationClosedAsync(IQueryable<GrievanceOutcomePublication> publications, Guid actorId,
        CancellationToken cancellationToken) => ExecuteAsync(() =>
        publications.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ClosedById, actorId), cancellationToken));

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new PersistenceException(PersistenceError.ConcurrentWrite, PersistenceConstraint.Other, exception);
        }
        catch (Exception exception) when (Translate(exception) is { } failure)
        {
            throw failure;
        }
    }

    private static PersistenceException? Translate(Exception exception)
    {
        var postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
        var error = postgres?.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => PersistenceError.Duplicate,
            PostgresErrorCodes.ForeignKeyViolation => PersistenceError.MissingReference,
            PostgresErrorCodes.SerializationFailure => PersistenceError.SerializationConflict,
            _ => (PersistenceError?)null
        };
        if (error is null) return null;

        var constraint = postgres?.ConstraintName switch
        {
            "IX_Departments_Name" => PersistenceConstraint.DepartmentName,
            "FK_Users_Departments_DepartmentId" => PersistenceConstraint.UserDepartment,
            "IX_Users_Email" or "IX_Users_NormalizedEmail" => PersistenceConstraint.UserEmail,
            "IX_Users_UniversityIssuer_UniversitySubject" => PersistenceConstraint.UniversityIdentity,
            "IX_UserRoles_UserId_RoleId" or "IX_UserRoles_UserId_RoleId_DepartmentId" => PersistenceConstraint.UserRole,
            "FK_ComplianceObligations_Departments_DepartmentId" => PersistenceConstraint.ObligationDepartment,
            "IX_ComplianceReviews_EvidenceId" => PersistenceConstraint.EvidenceReview,
            "IX_Grievances_Reference" => PersistenceConstraint.GrievanceReference,
            "IX_GrievanceCategories_NormalizedName" => PersistenceConstraint.GrievanceCategoryName,
            "PK_Grievances" => PersistenceConstraint.GrievanceSubmission,
            "FK_Grievances_Departments_DepartmentId" => PersistenceConstraint.GrievanceDepartment,
            "IX_GrievanceOutcomeReviews_ProposalId" => PersistenceConstraint.OutcomeReview,
            "PK_GrievanceOutcomePublications" => PersistenceConstraint.OutcomePublication,
            _ => PersistenceConstraint.Other
        };
        return new PersistenceException(error.Value, constraint, exception);
    }

    private sealed class WorkflowTransaction(IDbContextTransaction transaction) : IWorkflowTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (Translate(exception) is { } failure)
            {
                throw failure;
            }
        }

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
