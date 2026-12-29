using CGMS.API.Security;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Grievances.GrievanceReviewService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-reviews")]
[Authorize]
[RequireRoleScope(RoleNames.GrievanceReviewer)]
public sealed class GrievanceReviewController(GrievanceReviewService service, WorkflowAuditService audit) : WorkflowController
{

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await audit.ReadForRoleAsync(RoleNames.GrievanceReviewer, Scope, before, cancellationToken));
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetQueueAsync(Scope, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetReviewAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetReviewAsync(Scope, reference, cancellationToken));

    [HttpGet("{reference}/history")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetHistoryAsync(string reference, long? before, CancellationToken cancellationToken) =>
        Respond(await service.GetHistoryAsync(Scope, reference, before, cancellationToken));

    [HttpPost("{reference}/decision")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> DecideAsync(string reference, DecisionRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.DecideAsync(Scope, reference, request, cancellationToken));
}
