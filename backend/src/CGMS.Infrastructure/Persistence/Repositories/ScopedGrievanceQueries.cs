using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal static class ScopedGrievanceQueries
{
    public static IQueryable<Grievance> GrievancesInScope(this IWorkflowStore database, RoleScope scope) =>
        database.Query<Grievance>().Where(item => scope.OrganizationWide ||
            (item.DepartmentId.HasValue && scope.DepartmentIds.Contains(item.DepartmentId.Value)));

    public static IQueryable<Grievance> FindGrievanceInScope(this IWorkflowStore database, RoleScope scope, string reference)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        return database.GrievancesInScope(scope).Where(item => item.Reference == normalized);
    }
}
