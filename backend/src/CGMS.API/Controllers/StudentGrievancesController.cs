using System.Security.Cryptography;
using Microsoft.Extensions.Caching.Memory;
using CGMS.API.Security;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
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
    IDataProtectionProvider protection, IHostEnvironment environment, IConfiguration config, IMemoryCache cache, TimeProvider clock,
    OrganizationScope organization) : WorkflowController
{
    private string Address => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    // Reserve quota before any asynchronous work. One process owns this cache.
    private static readonly object QuotaLock = new();
    private sealed record Window(DateTimeOffset Until, int Count);

    private bool Take(object key, int limit, TimeSpan period)
    {
        lock (QuotaLock)
        {
            var now = clock.GetUtcNow();
            if (!cache.TryGetValue<Window>(key, out var window) || window is null || window.Until <= now)
                window = new(now + period, 0);
            if (window.Count >= limit) return false;
            cache.Set(key, window with { Count = window.Count + 1 }, period);
            return true;
        }
    }

    internal const string CodeRequestLimit = "StudentCodeRequest";
    internal const string CodeAttemptLimit = "StudentCodeAttempt";
    private const string CookieName = "CGMS.StudentVerification";
    private readonly ITimeLimitedDataProtector _sessionProtector = StudentProtector(protection, environment, organization);

    private static ITimeLimitedDataProtector StudentProtector(IDataProtectionProvider protection,
        IHostEnvironment environment, OrganizationScope organization)
    {
        var protector = protection.CreateProtector("CGMS.StudentGrievances.Session.v4",
            environment.IsDevelopment() ? AccountSession.DevelopmentRunId : "shared");
        if (organization.Slug is { } slug) protector = protector.CreateProtector(slug);
        return protector.ToTimeLimitedDataProtector();
    }

    private bool Enabled => config.GetValue("StudentGrievances:Enabled", environment.IsDevelopment());

    [HttpPost("request-code")]
    [ValidateCsrf]
    [EnableRateLimiting(CodeRequestLimit)]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> RequestCode(StudentIdRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var studentNumber = StudentRosterEntry.NormalizeStudentNumber(request.StudentId);
        if (studentNumber is null) return BadRequest(new { Error = "Enter your college-issued student ID (up to 64 characters)." });
        if (!verification.IsEnabled) return StatusCode(503, new { Error = "Student verification email is not configured." });

        await RevokeAsync();
        // Identical cooldown responses for known and unknown IDs. Repeats do not spend quota.
        var key = (CodeRequestLimit, organization.Slug, studentNumber);
        lock (QuotaLock)
        {
            var now = clock.GetUtcNow();
            if (cache.TryGetValue<DateTimeOffset>(key, out var until) && until > now)
                return Accepted(new { Message = "A code was requested recently. Check your email for the previous code or wait one minute before resending." });
            if (!Take((CodeRequestLimit, organization.Slug, studentNumber, Address), 8, TimeSpan.FromMinutes(10)))
                return StatusCode(429, new { Error = "Too many requests. Try again in ten minutes." });
            cache.Set(key, now.AddMinutes(1), TimeSpan.FromMinutes(1));
        }
        await verification.RequestCodeAsync(studentNumber, cancellationToken);
        return Accepted(new { Message = "If the ID is registered, check your school email. Requests within one minute use the same code." });
    }

    [HttpPost("verify-code")]
    [ValidateCsrf]
    [EnableRateLimiting(CodeAttemptLimit)]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> VerifyCode(VerifyRequest request, CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var studentNumber = StudentRosterEntry.NormalizeStudentNumber(request.StudentId);
        if (studentNumber is null ||
            request.Code is not { Length: 6 } code || !code.All(char.IsAsciiDigit))
            return BadRequest(new { Error = "Enter your college-issued student ID and six-digit code." });

        var studentId = await verification.VerifyAsync(studentNumber, code,
            issued => Take((CodeAttemptLimit, organization.Slug, studentNumber, Address, issued), 5, TimeSpan.FromMinutes(10)), cancellationToken);
        if (studentId is null) return BadRequest(new { Error = "The verification code is invalid or expired. Request a new one if needed." });

        WriteSession(new Ticket(studentId.Value.StudentId, studentId.Value.SessionId, clock.GetUtcNow().AddHours(1)));
        return NoContent();
    }

    [HttpGet("session")]
    public async Task<IActionResult> CheckSession(CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        var session = await ReadSessionAsync(cancellationToken);
        return session is null ? Unauthorized() : Ok(new
        {
            ExpiresInMs = Math.Max(0, (session.Value.ExpiresAt - clock.GetUtcNow()).TotalMilliseconds)
        });
    }

    [HttpPost("activity")]
    [ValidateCsrf]
    public async Task<IActionResult> RecordActivity(CancellationToken cancellationToken)
    {
        if (!Enabled) return NotFound();
        return await ResolveSessionAsync(cancellationToken) is null ? Unauthorized() : NoContent();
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
    public async Task<IActionResult> SignOutStudent()
    {
        await RevokeAsync();
        return NoContent();
    }

    private async Task<RoleScope?> ResolveSessionAsync(CancellationToken cancellationToken)
    {
        var session = await ReadSessionAsync(cancellationToken, touch: true);
        return session?.Scope;
    }

    private async Task<(RoleScope Scope, DateTimeOffset ExpiresAt)?> ReadSessionAsync(
        CancellationToken cancellationToken, bool touch = false)
    {
        var ticket = ReadTicket(out _);
        if (ticket is null) return null;
        var active = await verification.GetSessionAsync(ticket.StudentId, ticket.SessionId,
            AccountSession.IdleTimeout, touch, cancellationToken);
        if (active is null) return null;
        var deadline = active.Value.IdleDeadline;
        return (active.Value.Scope, deadline < ticket.Deadline ? deadline : ticket.Deadline);
    }

    private sealed record Ticket(Guid StudentId, Guid SessionId, DateTimeOffset Deadline);

    private Ticket? ReadTicket(out DateTimeOffset expiresAt)
    {
        expiresAt = default;
        if (!Request.Cookies.TryGetValue(CookieName, out var session)) return null;
        try
        {
            var value = _sessionProtector.Unprotect(session, out expiresAt);
            var ticket = System.Text.Json.JsonSerializer.Deserialize<Ticket>(value);
            return ticket?.Deadline > clock.GetUtcNow() ? ticket : null;
        }
        catch (CryptographicException) { return null; }
    }

    private async Task RevokeAsync()
    {
        if (ReadTicket(out _) is { } ticket)
            await verification.RevokeAsync(ticket.StudentId, ticket.SessionId, HttpContext.RequestAborted);
        Response.Cookies.Delete(CookieName, SessionCookie());
    }

    private void WriteSession(Ticket ticket)
    {
        var remaining = ticket.Deadline - clock.GetUtcNow();
        if (remaining <= TimeSpan.Zero) return;
        var options = SessionCookie();
        options.MaxAge = remaining;
        Response.Cookies.Append(CookieName,
            _sessionProtector.Protect(System.Text.Json.JsonSerializer.Serialize(ticket), options.MaxAge.Value), options);
    }

    private CookieOptions SessionCookie() => new()
    {
        Path = organization.Slug is { } slug ? $"/api/org/{slug}/student-grievances" : "/api/student-grievances",
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = !environment.IsDevelopment() || Request.IsHttps,
    };

    public sealed record StudentIdRequest(string? StudentId);
    public sealed record VerifyRequest(string? StudentId, string? Code);
}
