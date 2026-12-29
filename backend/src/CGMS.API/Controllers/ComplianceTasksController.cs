using CGMS.API.Security;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Compliance;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Compliance.ComplianceTaskService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/compliance/my-tasks")]
[Authorize]
[RequireRoleScope(RoleNames.ComplianceOwner)]
public sealed class ComplianceTasksController(ComplianceTaskService service, WorkflowAuditService audit) : WorkflowController
{

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await audit.ReadForRoleAsync(RoleNames.ComplianceOwner, Scope, before, cancellationToken));
    [HttpGet]
    public async Task<IActionResult> GetTasksAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetTasksAsync(Scope, cancellationToken));

    [HttpPut("{taskId:guid}/progress")]
    [RequestSizeLimit(16_384)]
    [ValidateCsrf]
    public async Task<IActionResult> UpdateProgressAsync(Guid taskId, ProgressRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.UpdateProgressAsync(Scope, taskId, request, cancellationToken));

    [HttpPost("{taskId:guid}/evidence")]
    [RequestSizeLimit(EvidenceFiles.MaximumSize + 32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> SubmitEvidenceAsync(Guid taskId, IFormFile file, [FromForm] string? note,
        CancellationToken cancellationToken) =>
        Respond(await service.SubmitEvidenceAsync(Scope, taskId, new EvidenceUpload(file.FileName, file.Length, file.OpenReadStream), note, cancellationToken));

    [HttpGet("{taskId:guid}/evidence/{evidenceId:guid}")]
    public async Task<IActionResult> DownloadEvidenceAsync(Guid taskId, Guid evidenceId,
        CancellationToken cancellationToken) =>
        Download(await service.DownloadEvidenceAsync(Scope, taskId, evidenceId, cancellationToken));
}
