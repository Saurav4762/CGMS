using CGMS.API.Security;
using CGMS.Application.Features.Administration;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[ResponseCache(NoStore = true)]
public sealed class StaffInvitationsController(StaffInvitationService invitations) : WorkflowController
{
    internal const string AcceptanceRateLimit = "InviteAcceptance";

    [HttpGet("api/admin/staff-invitations")]
    [Authorize(Roles = RoleNames.SystemAdministrator)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Respond(await invitations.ListAsync(cancellationToken));

    [HttpPost("api/admin/staff-invitations")]
    [Authorize(Roles = RoleNames.SystemAdministrator)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Invite(InviteRequest request, CancellationToken cancellationToken) =>
        Respond(await invitations.InviteAsync(request.Email, request.DepartmentId, cancellationToken, roleId: request.RoleId));

    [HttpPost("api/admin/staff-invitations/{id:guid}/cancel")]
    [Authorize(Roles = RoleNames.SystemAdministrator)]
    [ValidateCsrf]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        Respond(await invitations.CancelAsync(id, cancellationToken));

    [HttpPost("api/super-admin/administrator-invitation")]
    [Authorize(Roles = RoleNames.SuperAdmin)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> InviteAdministrator(AdministratorInviteRequest request, CancellationToken cancellationToken) =>
        Respond(await invitations.InviteAsync(request.Email, null, cancellationToken, grantsSystemAdministrator: true));

    [HttpPost("api/auth/staff-invitations/accept")]
    [AllowAnonymous]
    [EnableRateLimiting(AcceptanceRateLimit)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Accept(AcceptRequest request, CancellationToken cancellationToken) =>
        Respond(await invitations.AcceptAsync(request.Token, request.DisplayName, request.Password, cancellationToken));

    public sealed record InviteRequest(string? Email, Guid? DepartmentId, Guid? RoleId = null);
    public sealed record AdministratorInviteRequest(string? Email);
    public sealed record AcceptRequest(string? Token, string? DisplayName, string? Password);
}
