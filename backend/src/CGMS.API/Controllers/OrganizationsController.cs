using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Administration;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Controllers;

[ApiController]
[ResponseCache(NoStore = true)]
public sealed class OrganizationsController(OrganizationRegistry registry, OrganizationScope organization,
    IServiceScopeFactory scopes, ILogger<OrganizationsController> logger) : WorkflowController
{
    [HttpGet("api/organization")]
    [AllowAnonymous]
    public IActionResult Current() => organization.Slug is null
        ? Ok(new { Name = "Gomendra Multiple College" })
        : Ok(new { organization.Slug, organization.Name });

    [HttpGet("api/super-admin/organizations")]
    [Authorize(Roles = RoleNames.SuperAdmin)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok((await registry.ListAsync(cancellationToken)).Select(item => new { item.Slug, item.Name, item.Ready }));

    [HttpPost("api/super-admin/organizations")]
    [Authorize(Roles = RoleNames.SuperAdmin)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Create(CreateRequest request, CancellationToken cancellationToken)
    {
        var slug = request.Slug?.Trim().ToLowerInvariant();
        var name = request.Name?.Trim();
        if (slug is null || !OrganizationRouting.IsValidSlug(slug) || name is not { Length: > 0 and <= 200 })
            return BadRequest(new { Error = "Enter a name and a 2 to 48 character URL slug using letters, numbers and hyphens." });

        var item = await registry.ReserveAsync(slug, name, cancellationToken);
        if (item is null) return Conflict(new { Error = "This organization URL is already in use." });
        try
        {
            if (!item.Ready) await registry.MigrateAsync(item, cancellationToken);
        }
        catch (Exception error) when (error is NpgsqlException or DbUpdateException)
        {
            logger.LogWarning("Database setup for organization {Slug} failed ({ErrorType}).", slug, error.GetType().Name);
            return Respond(WorkflowResult.Retry("The database could not be provisioned. Check PostgreSQL permissions and retry with the same name and URL slug."));
        }
        return Ok(new { item.Slug, item.Name, Ready = true });
    }

    [HttpPost("api/super-admin/organizations/{slug}/administrator-invitation")]
    [Authorize(Roles = RoleNames.SuperAdmin)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Invite(string slug, StaffInvitationsController.AdministratorInviteRequest request,
        CancellationToken cancellationToken)
    {
        if (!OrganizationRouting.IsValidSlug(slug)) return NotFound();
        var item = await registry.FindAsync(slug, cancellationToken);
        if (item is not { Ready: true }) return NotFound();

        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<OrganizationScope>().Set(item.Slug, item.Name, item.DatabaseName);
        var invitations = scope.ServiceProvider.GetRequiredService<StaffInvitationService>();
        var actor = new RoleScope(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), User.Identity!.Name!, true, []);
        return Respond(await invitations.InviteAsync(request.Email, null, cancellationToken, grantsSystemAdministrator: true, actor: actor));
    }

    public sealed record CreateRequest(string? Name, string? Slug);
}
