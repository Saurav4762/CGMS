using CGMS.API.Demo;
using CGMS.API.Security;
using CGMS.Application.Features.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/demo")]
[ResponseCache(NoStore = true)]
public sealed class DemoController(DemoWorkspace demo, AccountAuthenticationService authentication) : ControllerBase
{
    [HttpGet("accounts")]
    public IActionResult ListAccounts() => demo.Allows(HttpContext)
        ? Ok(new
        {
            Accounts = DemoWorkspace.Accounts.Select(account => new { account.Label, account.Email }),
            Student = new { DemoWorkspace.StudentId, Email = DemoWorkspace.StudentEmail }
        })
        : NotFound();

    [HttpGet("staff-credentials")]
    public IActionResult StaffCredentials() => demo.Allows(HttpContext)
        ? Ok(DemoWorkspace.Accounts.Where(account => account.ShareForDemo)
            .Select(account => new { account.Label, account.Email, Password = demo.PasswordFor(account) }))
        : NotFound();

    [HttpPost("sign-in")]
    [RequestSizeLimit(1_024)]
    [ValidateCsrf]
    [EnableRateLimiting(AuthController.SignInRateLimit)]
    public async Task<IActionResult> SignIn(DemoSignInRequest request, CancellationToken cancellationToken)
    {
        if (!demo.Allows(HttpContext)) return NotFound();
        var demoAccount = DemoWorkspace.Accounts.SingleOrDefault(account => account.Email == request.Email);
        if (demoAccount is null) return BadRequest(new { Error = "Choose a demo account." });

        var account = await authentication.AuthenticateAsync(demoAccount.Email, demo.PasswordFor(demoAccount), cancellationToken);
        if (account is null || !account.Roles.Any(grant => grant.Role == demoAccount.Role))
            return Conflict(new { Error = "This demo account is no longer available." });

        await HttpContext.SignInAsync(AccountSession.CreatePrincipal(account));
        return NoContent();
    }

    public sealed record DemoSignInRequest(string? Email);
}
