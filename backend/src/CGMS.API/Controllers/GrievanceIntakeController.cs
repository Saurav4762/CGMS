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

    [HttpGet("audit-log")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await service.GetAuditLogAsync(Scope, before, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetCaseAsync(Scope, reference, cancellationToken));

    [HttpGet("{reference}/history")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetHistoryAsync(string reference, long? before, CancellationToken cancellationToken) =>
        Respond(await service.GetHistoryAsync(Scope, reference, before, cancellationToken));

    [HttpPost("{reference}/cancel")]
    [RequestSizeLimit(16_384)]
    [ValidateCsrf]
    public async Task<IActionResult> CancelAsync(string reference, CancelRequest request, CancellationToken cancellationToken) =>
        Respond(await service.CancelAsync(Scope, reference, request.Reason, cancellationToken));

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

    public sealed record CancelRequest(string? Reason);
}
