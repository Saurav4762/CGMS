using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Compliance;

public static class ComplianceObligationScope
{
    public static IQueryable<ComplianceObligation> InScope(this IQueryable<ComplianceObligation> obligations, RoleScope scope) =>
        obligations.Where(obligation => scope.OrganizationWide || scope.DepartmentIds.Contains(obligation.DepartmentId));
}
