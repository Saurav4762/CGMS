using CGMS.API.Security;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Grievances.GrievanceClosureService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-closures")]
[Authorize]
[RequireRoleScope(RoleNames.GrievanceReviewer)]
public sealed class GrievanceClosureController(GrievanceClosureService service) : WorkflowController
{
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetQueueAsync(Scope, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetCaseAsync(Scope, reference, cancellationToken));

    [HttpPost("{reference}/share")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> ShareAsync(string reference, ShareRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.ShareAsync(Scope, reference, request, cancellationToken));

    [HttpPost("{reference}/close")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> CloseAsync(string reference, CloseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.CloseAsync(Scope, reference, request, cancellationToken));
}
