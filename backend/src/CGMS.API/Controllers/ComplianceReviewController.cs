using CGMS.API.Security;
using CGMS.Application.Features.Compliance;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Compliance.ComplianceReviewService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/compliance/review-queue")]
[Authorize]
[RequireRoleScope(RoleNames.ComplianceManager)]
public sealed class ComplianceReviewController(ComplianceReviewService service) : WorkflowController
{
    [HttpGet]
    public async Task<IActionResult> GetQueueAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetQueueAsync(Scope, cancellationToken));

    [HttpPost("{taskId:guid}/decision")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> RecordDecisionAsync(Guid taskId, ReviewRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.RecordDecisionAsync(Scope, taskId, request, cancellationToken));
}
