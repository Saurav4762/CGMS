using CGMS.API.Security;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Compliance;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Compliance.ComplianceObligationService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/compliance")]
[Authorize]
[RequireRoleScope(RoleNames.ComplianceManager)]
public sealed class ComplianceController(ComplianceObligationService service, WorkflowAuditService audit) : WorkflowController
{

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await audit.ReadForRoleAsync(RoleNames.ComplianceManager, Scope, before, cancellationToken));
    [HttpGet("register")]
    public async Task<IActionResult> GetRegisterAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetRegisterAsync(Scope, cancellationToken));

    [HttpGet("obligations/{obligationId:guid}")]
    public async Task<IActionResult> GetObligationAsync(Guid obligationId, CancellationToken cancellationToken) =>
        Respond(await service.GetObligationAsync(Scope, obligationId, cancellationToken));

    [HttpGet("obligations/{obligationId:guid}/tasks/{taskId:guid}/evidence/{evidenceId:guid}")]
    public async Task<IActionResult> DownloadEvidenceAsync(Guid obligationId, Guid taskId, Guid evidenceId,
        CancellationToken cancellationToken) =>
        Download(await service.DownloadEvidenceAsync(Scope, obligationId, taskId, evidenceId, cancellationToken));

    [HttpPost("obligations")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> CreateObligationAsync(CreateObligationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.CreateObligationAsync(Scope, request, cancellationToken), "/api/compliance/obligations");

    [HttpPost("obligations/{obligationId:guid}/tasks")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> AssignTaskAsync(Guid obligationId, AssignTaskRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.AssignTaskAsync(Scope, obligationId, request, cancellationToken));

    [HttpPut("obligations/{obligationId:guid}/tasks/{taskId:guid}/owner")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> ReassignTaskAsync(Guid obligationId, Guid taskId, ReassignTaskRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.ReassignTaskAsync(Scope, obligationId, taskId, request, cancellationToken));
}
