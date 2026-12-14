using System.Security.Claims;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace CGMS.API.Security;

internal static class AuthEndpoints
{
    public const string SignInRateLimit = "SignIn";

    public static void MapAccountEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapGet("/csrf", GetCsrfToken).AllowAnonymous();
        auth.MapPost("/sign-in", SignInAsync).AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit)
            .WithMetadata(new RequestSizeLimitAttribute(8192));
        auth.MapPost("/sign-out", SignOutAsync).RequireAuthorization();
        auth.MapGet("/me", GetCurrentUserAsync).RequireAuthorization();

    }

    private static IResult GetCsrfToken(HttpContext context, IAntiforgery antiforgery)
    {
        var token = antiforgery.GetAndStoreTokens(context).RequestToken;
        return TypedResults.Ok(new { Token = token });
    }

    private static async Task<IResult> SignInAsync(SignInRequest request, HttpContext context,
        IAntiforgery antiforgery, AccountLogin login, AccountSession session, CgmsDbContext database)
    {
        if (!await antiforgery.IsRequestValidAsync(context))
        {
            return TypedResults.BadRequest(new { Error = "A valid CSRF token is required." });
        }

        var user = await login.VerifyAsync(database, request.Email, request.Password, context.RequestAborted);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var grants = await session.GetGrantsAsync(user.Id, context.RequestAborted);
        await context.SignInAsync(AccountSession.CreatePrincipal(user, grants));
        return TypedResults.NoContent();
    }

    private static async Task<IResult> SignOutAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (!await antiforgery.IsRequestValidAsync(context))
        {
            return TypedResults.BadRequest(new { Error = "A valid CSRF token is required." });
        }

        await context.SignOutAsync();
        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetCurrentUserAsync(HttpContext context, AccountSession session)
    {
        var user = context.User;
        var id = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var grants = await session.GetGrantsAsync(id, context.RequestAborted);
        context.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new
        {
            Id = id,
            DisplayName = user.Identity!.Name,
            Email = user.FindFirstValue(ClaimTypes.Email),
            Roles = grants
        });
    }

    private sealed record SignInRequest(string? Email, string? Password);
}
