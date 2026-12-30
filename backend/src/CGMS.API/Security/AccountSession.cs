using System.Security.Claims;
using CGMS.Application.Features.Authentication;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CGMS.API.Security;

internal sealed class AccountSession(AccountAuthenticationService authentication, UniversitySignIn universitySignIn,
    IWebHostEnvironment environment, OrganizationScope organization) : CookieAuthenticationEvents
{
    internal static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(5);
    internal static readonly string DevelopmentRunId = Guid.NewGuid().ToString("N");
    internal const string NavigationSessionItem = "cgms:navigation-session";
    private const string DevelopmentRunItem = "cgms:development-run";
    private const string UniversitySession = "cgms:university-session";
    private const string OrganizationItem = "cgms:organization";

    public override Task SigningIn(CookieSigningInContext context)
    {
        context.Properties.Items[NavigationSessionItem] = Guid.NewGuid().ToString("N");
        if (organization.Slug is { } slug) context.Properties.Items[OrganizationItem] = slug;
        if (environment.IsDevelopment())
            context.Properties.Items[DevelopmentRunItem] = DevelopmentRunId;
        return Task.CompletedTask;
    }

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
        if (context.Properties.IssuedUtc is { } issuedAt && context.Properties.ExpiresUtc is { } expiresAt &&
            expiresAt - issuedAt <= IdleTimeout &&
            context.Properties.Items.ContainsKey(NavigationSessionItem) &&
            context.Properties.GetString(OrganizationItem) == organization.Slug &&
            (!environment.IsDevelopment() ||
             context.Properties.Items.TryGetValue(DevelopmentRunItem, out var runId) && runId == DevelopmentRunId) &&
            (!university || universitySignIn.Enabled) &&
            Guid.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var account = await authentication.GetActiveAccountAsync(userId, university ? universitySignIn.Issuer : null, cancellationToken);
            if (account is not null)
            {
                context.ReplacePrincipal(CreatePrincipal(account, university));
                // Session and CSRF checks can run without interaction and must not extend the idle window.
                context.ShouldRenew = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<PassiveSessionCheckAttribute>() is null;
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

[AttributeUsage(AttributeTargets.Method)]
internal sealed class PassiveSessionCheckAttribute : Attribute;
