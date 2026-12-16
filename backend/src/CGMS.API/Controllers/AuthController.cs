using System.Security.Claims;
using CGMS.API.Security;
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
public sealed class AuthController(IAntiforgery antiforgery, AccountLogin login, AccountSession session,
    CgmsDbContext database) : ControllerBase
{
    internal const string SignInRateLimit = "SignIn";

    [HttpGet("csrf")]
    [AllowAnonymous]
    public IActionResult GetCsrfToken() => Ok(new { Token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpPost("sign-in")]
    [AllowAnonymous]
    [EnableRateLimiting(SignInRateLimit)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SignInAccount(SignInRequest request, CancellationToken cancellationToken)
    {
        var user = await login.VerifyAsync(database, request.Email, request.Password, cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var grants = await session.GetGrantsAsync(user.Id, cancellationToken);
        await HttpContext.SignInAsync(AccountSession.CreatePrincipal(user, grants));
        return NoContent();
    }

    [HttpPost("sign-out")]
    [ValidateCsrf]
    public async Task<IActionResult> SignOutAccount()
    {
        await HttpContext.SignOutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetCurrentUser(CancellationToken cancellationToken)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var grants = await session.GetGrantsAsync(id, cancellationToken);
        return Ok(new
        {
            Id = id,
            DisplayName = User.Identity!.Name,
            Email = User.FindFirstValue(ClaimTypes.Email),
            Roles = grants
        });
    }

    public sealed record SignInRequest(string? Email, string? Password);
}
