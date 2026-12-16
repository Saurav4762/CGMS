using System.Security.Claims;
using CGMS.API.Security;
using CGMS.API.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public sealed class AuthController(IAntiforgery antiforgery, AccountAuthenticationService authentication) : ControllerBase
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
        var principal = await authentication.AuthenticateAsync(request.Email, request.Password, cancellationToken);
        if (principal is null)
        {
            return Unauthorized();
        }

        await HttpContext.SignInAsync(principal);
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
        return Ok(await authentication.GetCurrentAccountAsync(id, User.Identity!.Name!, User.FindFirstValue(ClaimTypes.Email),
            cancellationToken));
    }

    public sealed record SignInRequest(string? Email, string? Password);
}
