using System.Security.Claims;
using CGMS.Application.Features.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CGMS.API.Security;

internal sealed class AccountSession(AccountAuthenticationService authentication, UniversitySignIn universitySignIn) : CookieAuthenticationEvents
{
    private const string UniversitySession = "cgms:university-session";

    internal static ClaimsPrincipal CreatePrincipal(CurrentAccount account, bool university = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.DisplayName),
            new(ClaimTypes.Email, account.Email!)
        };
        if (university) claims.Add(new Claim(UniversitySession, "true"));
        claims.AddRange(account.Roles.Where(grant => grant.DepartmentId is null)
            .Select(grant => new Claim(ClaimTypes.Role, grant.Role)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        var university = context.Principal?.HasClaim(UniversitySession, "true") == true;
        if ((!university || universitySignIn.Enabled) &&
            Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var account = await authentication.GetActiveAccountAsync(userId, university ? universitySignIn.Issuer : null, cancellationToken);
            if (account is not null)
            {
                context.ReplacePrincipal(CreatePrincipal(account, university));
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
