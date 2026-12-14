using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Domain.Entities;

namespace CGMS.API.Compliance;

internal sealed record ComplianceScope(Guid UserId, bool OrganizationWide, Guid[] DepartmentIds)
{
    public bool Includes(Guid departmentId) => OrganizationWide || DepartmentIds.Contains(departmentId);
}

internal static class ComplianceScopeFilter
{
    public static async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next,
        string role)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return TypedResults.Forbid();
        }

        var session = http.RequestServices.GetRequiredService<AccountSession>();
        var grants = await session.GetGrantsAsync(userId, http.RequestAborted);
        var roleGrants = grants.Where(grant => grant.Role == role).ToArray();
        if (roleGrants.Length == 0)
        {
            return TypedResults.Forbid();
        }

        var scope = new ComplianceScope(
            userId,
            roleGrants.Any(grant => grant.DepartmentId is null),
            roleGrants.Where(grant => grant.DepartmentId.HasValue)
                .Select(grant => grant.DepartmentId!.Value).ToArray());
        http.Features.Set(scope);
        http.Response.Headers.CacheControl = "no-store";
        return await next(context);
    }
}
