using System.Security.Claims;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Security;

public sealed class AccountSession(CgmsDbContext database) : CookieAuthenticationEvents
{
    internal Task<RoleGrant[]> GetGrantsAsync(Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.UserRoles
         join role in database.Roles on grant.RoleId equals role.Id
         where grant.UserId == userId
         orderby role.Name, grant.DepartmentId
         select new RoleGrant(role.Name, grant.DepartmentId)).ToArrayAsync(cancellationToken);

    internal static ClaimsPrincipal CreatePrincipal(User user, IEnumerable<RoleGrant> grants)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Email, user.Email)
        };
        claims.AddRange(grants.Where(grant => grant.DepartmentId is null)
            .Select(grant => new Claim(ClaimTypes.Role, grant.Role)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        if (Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var user = await database.Users.AsNoTracking().SingleOrDefaultAsync(
                account => account.Id == userId && account.IsActive && account.PasswordHash != null, cancellationToken);
            if (user is not null)
            {
                var grants = await GetGrantsAsync(user.Id, cancellationToken);
                context.ReplacePrincipal(CreatePrincipal(user, grants));
                return;
            }
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}

internal sealed record RoleGrant(string Role, Guid? DepartmentId);
