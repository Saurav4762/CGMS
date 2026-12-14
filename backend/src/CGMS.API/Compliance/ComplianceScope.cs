using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Domain.Entities;

namespace CGMS.API.Compliance;

internal sealed record ComplianceScope(bool OrganizationWide, Guid[] DepartmentIds)
{
    public bool Includes(Guid departmentId) => OrganizationWide || DepartmentIds.Contains(departmentId);
}

internal sealed class ComplianceScopeFilter(AccountSession accountSession) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Forbid();
        }

        var grants = await accountSession.GetGrantsAsync(userId, http.RequestAborted);
        var managerGrants = grants.Where(grant => grant.Role == RoleNames.ComplianceManager).ToArray();
        if (managerGrants.Length == 0)
        {
            return TypedResults.Forbid();
        }

        var scope = new ComplianceScope(
            managerGrants.Any(grant => grant.DepartmentId is null),
            managerGrants.Where(grant => grant.DepartmentId.HasValue)
                .Select(grant => grant.DepartmentId!.Value).ToArray());
        http.Features.Set(scope);
        http.Response.Headers.CacheControl = "no-store";
        return await next(context);
    }
}
