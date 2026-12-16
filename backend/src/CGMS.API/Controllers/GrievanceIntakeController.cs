using CGMS.API.Security;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Grievances.GrievanceIntakeService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-intake")]
[Authorize]
[RequireRoleScope(RoleNames.GrievanceIntakeOfficer)]
public sealed class GrievanceIntakeController(GrievanceIntakeService service) : WorkflowController
{
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetQueueAsync(Scope, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetCaseAsync(Scope, reference, cancellationToken));

    [HttpPost("{reference}/acknowledge")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AcknowledgeAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.AcknowledgeAsync(Scope, reference, cancellationToken));

    [HttpPut("{reference}/category")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CategorizeAsync(string reference, CategorizeRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.CategorizeAsync(Scope, reference, request, cancellationToken));

    [HttpPost("{reference}/assignment")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AssignAsync(string reference, AssignRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.AssignAsync(Scope, reference, request, cancellationToken));
}
