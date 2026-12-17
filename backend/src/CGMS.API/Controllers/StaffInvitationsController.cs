using CGMS.API.Security;
using CGMS.Application.Features.Administration;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CGMS.API.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.SystemAdministrator)]
[ResponseCache(NoStore = true)]
public sealed class StaffInvitationsController(StaffInvitationService invitations) : WorkflowController
{
    internal const string AcceptanceRateLimit = "InviteAcceptance";

    [HttpGet("api/admin/staff-invitations")]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Respond(await invitations.ListAsync(cancellationToken));

    [HttpPost("api/admin/staff-invitations")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Invite(InviteRequest request, CancellationToken cancellationToken) =>
        Respond(await invitations.InviteAsync(request.Email, request.DepartmentId, cancellationToken));

    [HttpPost("api/admin/staff-invitations/{id:guid}/cancel")]
    [ValidateCsrf]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        Respond(await invitations.CancelAsync(id, cancellationToken));

    [HttpPost("api/auth/staff-invitations/accept")]
    [AllowAnonymous]
    [EnableRateLimiting(AcceptanceRateLimit)]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> Accept(AcceptRequest request, CancellationToken cancellationToken) =>
        Respond(await invitations.AcceptAsync(request.Token, request.DisplayName, request.Password, cancellationToken));

    public sealed record InviteRequest(string? Email, Guid? DepartmentId);
    public sealed record AcceptRequest(string? Token, string? DisplayName, string? Password);
}
