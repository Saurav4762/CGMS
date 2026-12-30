using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Application.Features.Authentication;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public sealed class AuthController(IAntiforgery antiforgery, AccountAuthenticationService authentication,
    OrganizationScope organization) : ControllerBase
{
    internal const string SignInRateLimit = "SignIn";

    [HttpGet("csrf")]
    [AllowAnonymous]
    [PassiveSessionCheck]
    public IActionResult GetCsrfToken() => Ok(new { Token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpGet("university")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> UniversityStatus([FromServices] IAuthenticationSchemeProvider schemes) =>
        Ok(new { Enabled = organization.Slug is null && await schemes.GetSchemeAsync(UniversitySignIn.Scheme) is not null });

    [HttpGet("university/sign-in")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> StartUniversitySignIn([FromServices] IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync(UniversitySignIn.Scheme) is null) return NotFound();
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect("/");
        var properties = new AuthenticationProperties { RedirectUri = "/" };
        if (TabCookieManager.Normalize(Request.Query[TabCookieManager.TabKey].ToString()) is { } tab)
            properties.Items[TabCookieManager.TabKey] = tab;
        return Challenge(properties, UniversitySignIn.Scheme);
    }

    [HttpPost("sign-in")]
    [AllowAnonymous]
    [EnableRateLimiting(SignInRateLimit)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SignInAccount(SignInRequest request, CancellationToken cancellationToken)
    {
        var account = await authentication.AuthenticateAsync(request.Email, request.Password, cancellationToken);
        if (account is null)
        {
            return Unauthorized();
        }

        await HttpContext.SignInAsync(AccountSession.CreatePrincipal(account));
        return NoContent();
    }

    [HttpPost("sign-out")]
    [ValidateCsrf]
    [PassiveSessionCheck]
    public async Task<IActionResult> SignOutAccount()
    {
        await HttpContext.SignOutAsync();
        return NoContent();
    }

    [HttpGet("session")]
    [ResponseCache(NoStore = true)]
    [PassiveSessionCheck]
    public async Task<IActionResult> CheckSession()
    {
        var ticket = await HttpContext.AuthenticateAsync();
        if (ticket.Properties?.ExpiresUtc is not { } expiresAt) return Unauthorized();
        return Ok(new { ExpiresInMs = Math.Max(0, (expiresAt - DateTimeOffset.UtcNow).TotalMilliseconds) });
    }

    [HttpPost("activity")]
    [ValidateCsrf]
    public IActionResult RecordActivity() => NoContent();

    [HttpGet("me")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetCurrentUser(CancellationToken cancellationToken)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var ticket = await HttpContext.AuthenticateAsync();
        if (ticket.Properties is null ||
            !ticket.Properties.Items.TryGetValue(AccountSession.NavigationSessionItem, out var navigationSessionId) ||
            navigationSessionId is null) return Unauthorized();
        var account = await authentication.GetCurrentAccountAsync(id, User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Email),
            cancellationToken, User.IsInRole(RoleNames.SuperAdmin));
        return Ok(new { account.Id, account.DisplayName, account.Email, account.Roles, NavigationSessionId = navigationSessionId });
    }
}
