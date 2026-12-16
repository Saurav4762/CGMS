using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CGMS.API.Security;

internal sealed record RoleScope(Guid UserId, string DisplayName, bool OrganizationWide, Guid[] DepartmentIds)
{
    public bool Includes(Guid departmentId) => OrganizationWide || DepartmentIds.Contains(departmentId);
}

[AttributeUsage(AttributeTargets.Class)]
internal sealed class RequireRoleScopeAttribute(string role) : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            context.Result = new ForbidResult();
            return;
        }

        var session = http.RequestServices.GetRequiredService<AccountSession>();
        var grants = await session.GetGrantsAsync(userId, http.RequestAborted);
        var roleGrants = grants.Where(grant => grant.Role == role).ToArray();
        if (roleGrants.Length == 0)
        {
            context.Result = new ForbidResult();
            return;
        }

        var scope = new RoleScope(
            userId,
            http.User.Identity!.Name!,
            roleGrants.Any(grant => grant.DepartmentId is null),
            roleGrants.Where(grant => grant.DepartmentId.HasValue)
                .Select(grant => grant.DepartmentId!.Value).ToArray());
        http.Features.Set(scope);
        http.Response.Headers.CacheControl = "no-store";
    }
}
