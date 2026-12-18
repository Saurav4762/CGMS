using System.Security.Cryptography;
using CGMS.API.Security;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Application.Features.Grievances;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/student-grievances")]
[ResponseCache(NoStore = true)]
public sealed class StudentGrievancesController(StudentVerificationService verification, GrievanceSubmissionService submissions,
    IDataProtectionProvider protection, IHostEnvironment environment, IConfiguration config) : WorkflowController
{
    internal const string CodeRequestLimit = "StudentCodeRequest";
    internal const string CodeAttemptLimit = "StudentCodeAttempt";
    private const string CookieName = "CGMS.StudentVerification";
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(30);
    private readonly ITimeLimitedDataProtector _sessionProtector =
        protection.CreateProtector("CGMS.StudentGrievances.Session.v1").ToTimeLimitedDataProtector();

    private bool Enabled => config.GetValue("StudentGrievances:Enabled", environment.IsDevelopment());

    [HttpPost("request-code")]
    [ValidateCsrf]
    [EnableRateLimiting(CodeRequestLimit)]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> RequestCode(StudentIdRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        if (!TryStudentNumber(request.StudentId, out var studentNumber)) return BadRequest(new { Error = "Enter a four-digit student ID." });
        if (!verification.IsEnabled) return StatusCode(503, new { Error = "Student verification email is not configured." });

        // Clear any previous roster session before starting a new verification.
        Response.Cookies.Delete(CookieName, SessionCookie());
        await verification.RequestCodeAsync(studentNumber, cancellationToken);
        return Accepted(new { Message = "If the ID is on the roster, check the email registered with your school." });
    }

    [HttpPost("verify-code")]
    [ValidateCsrf]
    [EnableRateLimiting(CodeAttemptLimit)]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> VerifyCode(VerifyRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        if (!TryStudentNumber(request.StudentId, out var studentNumber) ||
            request.Code is not { Length: 6 } code || !code.All(char.IsAsciiDigit))
            return BadRequest(new { Error = "Enter your four-digit student ID and six-digit code." });

        var studentId = await verification.VerifyAsync(studentNumber, code, cancellationToken);
        if (studentId is null) return BadRequest(new { Error = "The verification code is invalid or expired. Request a new one if needed." });

        var options = SessionCookie();
        options.MaxAge = SessionLifetime;
        Response.Cookies.Append(CookieName, _sessionProtector.Protect(studentId.Value.ToString("D"), SessionLifetime), options);
        return NoContent();
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var scope = await ResolveSessionAsync(cancellationToken);
        return scope is null ? Unauthorized() : Respond(await submissions.GetCasesAsync(scope, cancellationToken, isRosterStudent: true));
    }

    [HttpGet("{reference}")]
    public async Task<IActionResult> Details(string reference, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var scope = await ResolveSessionAsync(cancellationToken);
        return scope is null ? Unauthorized() : Respond(await submissions.GetCaseAsync(scope, reference, cancellationToken, isRosterStudent: true));
    }

    [HttpPost]
    [ValidateCsrf]
    [RequestSizeLimit(32_768)]
    public async Task<IActionResult> Submit(GrievanceSubmissionService.SubmitRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var scope = await ResolveSessionAsync(cancellationToken);
        return scope is null ? Unauthorized() :
            Respond(await submissions.SubmitAsync(scope, request, cancellationToken, isRosterStudent: true), "/api/student-grievances");
    }

    [HttpPost("sign-out")]
    [ValidateCsrf]
    public IActionResult SignOutStudent()
    {
        Response.Cookies.Delete(CookieName, SessionCookie());
        return NoContent();
    }

    private async Task<RoleScope?> ResolveSessionAsync(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(CookieName, out var session)) return null;
        string value;
        try { value = _sessionProtector.Unprotect(session); }
        catch (CryptographicException) { return null; }
        return Guid.TryParse(value, out var studentId) ? await verification.GetScopeAsync(studentId, cancellationToken) : null;
    }

    private CookieOptions SessionCookie() => new()
    {
        Path = "/api/student-grievances",
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = !environment.IsDevelopment() || Request.IsHttps,
    };

    private static bool TryStudentNumber(string? text, out int id)
    {
        id = 0;
        return text is { Length: 4 } && text.All(char.IsAsciiDigit) && int.TryParse(text, out id) && id >= 1000;
    }

    public sealed record StudentIdRequest(string? StudentId);
    public sealed record VerifyRequest(string? StudentId, string? Code);
}
