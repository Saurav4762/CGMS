using CGMS.API.Security;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Grievances.GrievanceCaseService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/grievance-cases")]
[Authorize]
[RequireRoleScope(RoleNames.CaseOfficer)]
public sealed class GrievanceCasesController(GrievanceCaseService service, WorkflowAuditService audit) : WorkflowController
{

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLogAsync(long? before, CancellationToken cancellationToken) =>
        Respond(await audit.ReadForRoleAsync(RoleNames.CaseOfficer, Scope, before, cancellationToken));
    [HttpGet]
    public async Task<IActionResult> GetCasesAsync(CancellationToken cancellationToken) =>
        Respond(await service.GetCasesAsync(Scope, cancellationToken));

    [HttpGet("{reference}")]
    public async Task<IActionResult> GetCaseAsync(string reference, CancellationToken cancellationToken) =>
        Respond(await service.GetCaseAsync(Scope, reference, cancellationToken));

    [HttpPost("{reference}/notes")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> AddNoteAsync(string reference, CaseText request,
        CancellationToken cancellationToken) =>
        Respond(await service.AddNoteAsync(Scope, reference, request, cancellationToken));

    [HttpPost("{reference}/outcomes")]
    [RequestSizeLimit(32_768)]
    [ValidateCsrf]
    public async Task<IActionResult> ProposeOutcomeAsync(string reference, CaseText request,
        CancellationToken cancellationToken) =>
        Respond(await service.ProposeOutcomeAsync(Scope, reference, request, cancellationToken));
}
