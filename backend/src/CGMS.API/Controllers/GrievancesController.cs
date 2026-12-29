using CGMS.API.Security;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Grievances.GrievanceSubmissionService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievances")]
[Authorize]
[RequireRoleScope(RoleNames.Filer)]
public sealed class GrievancesController(GrievanceSubmissionService service, WorkflowAuditService audit) : WorkflowController
{

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await audit.ReadForRoleAsync(RoleNames.Filer, Scope, before, cancellationToken));
    [HttpGet]
    public async Task<IActionResult> GetCasesAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetCasesAsync(Scope, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetCaseAsync(Scope, reference, cancellationToken));

    [HttpPost]
    [RequestSizeLimit(36_864)]
    [ValidateCsrf]
    public async Task<IActionResult> SubmitAsync(SubmitRequest request, CancellationToken cancellationToken) =>
        Respond(await service.SubmitAsync(Scope, request, cancellationToken), "/api/grievances");
}
