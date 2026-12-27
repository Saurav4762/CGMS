using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Application.Features.Administration;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Deadlines;
using CGMS.Application.Features.Reporting;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static CGMS.Application.Features.Administration.AdministrationService;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
[ResponseCache(NoStore = true)]
public sealed class AdminController(AdministrationService service, GrievanceCategoryService categories,
    ReportingService reporting, WorkflowAuditService audit, WorkflowDeadlineService deadlines) : WorkflowController
{
    [HttpGet("workflow-deadlines")]
    public async Task<IActionResult> GetWorkflowDeadlines(CancellationToken cancellationToken) =>
        Respond(await deadlines.ReadAsync(cancellationToken));

    [HttpPut("workflow-deadlines")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SetWorkflowDeadlines(WorkflowDeadlineService.Settings request,
        CancellationToken cancellationToken) => Respond(await deadlines.UpdateAsync(request, cancellationToken));

    [HttpGet("reporting/grievances")]
    public async Task<IActionResult> GetReportedGrievances([FromQuery] string status, [FromQuery] string? department,
        [FromQuery] int? page, CancellationToken cancellationToken) =>
        Respond(await reporting.GetGrievancesAsync(status, department, page, cancellationToken));

    [HttpGet("reporting")]
    public async Task<IActionResult> GetReporting([FromQuery] DateOnly asOf, [FromQuery] string? department,
        [FromQuery] string? deadlines, [FromQuery] int? page, CancellationToken cancellationToken) =>
        Respond(await reporting.GetAsync(asOf, department, deadlines, page, cancellationToken));

    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLog([FromQuery] string? workflow, [FromQuery] string? reference, [FromQuery] long? before,
        [FromQuery] bool latest, [FromQuery] string? status, CancellationToken cancellationToken) =>
        Respond(await audit.ReadAsync(workflow, reference, before, cancellationToken, latest, status));

    [HttpGet("roles")]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken) =>
        Respond(await service.GetRoles(cancellationToken));

    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments(CancellationToken cancellationToken) =>
        Respond(await service.GetDepartments(cancellationToken));

    [HttpGet("departments/{departmentId:guid}")]
    public async Task<IActionResult> GetDepartment(Guid departmentId, CancellationToken cancellationToken) =>
        Respond(await service.GetDepartment(departmentId, cancellationToken));

    [HttpPut("departments/{departmentId:guid}/escalation-contact")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SetEscalationContact(Guid departmentId, EscalationContactRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.SetEscalationContactAsync(departmentId, request, cancellationToken));

    [HttpGet("grievance-categories")]
    public async Task<IActionResult> GetGrievanceCategories(CancellationToken cancellationToken) =>
        Respond(await categories.ListAsync(cancellationToken));

    [HttpPost("grievance-categories")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CreateGrievanceCategory(GrievanceCategoryService.CreateRequest request,
        CancellationToken cancellationToken) => Respond(await categories.CreateAsync(request, cancellationToken));

    [HttpPut("grievance-categories/{categoryId:guid}")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> UpdateGrievanceCategory(Guid categoryId, GrievanceCategoryService.UpdateRequest request,
        CancellationToken cancellationToken) => Respond(await categories.UpdateAsync(categoryId, request, cancellationToken));

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(CancellationToken cancellationToken) =>
        Respond(await service.GetUsers(cancellationToken));

    [HttpGet("users/{userId:guid}")]
    public async Task<IActionResult> GetUser(Guid userId, CancellationToken cancellationToken) =>
        Respond(await service.GetUser(userId, cancellationToken));

    [HttpPost("departments")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CreateDepartmentAsync(CreateDepartmentRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.CreateDepartmentAsync(request, cancellationToken), "/api/admin/departments");

    [HttpPut("users/{userId:guid}/department")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SetDepartmentAsync(Guid userId, SetDepartmentRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.SetDepartmentAsync(userId, request, cancellationToken));

    [HttpPost("users/{userId:guid}/roles")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AssignRoleAsync(Guid userId, AssignRoleRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.AssignRoleAsync(AdministratorActor(), userId, request, cancellationToken));

    [HttpPost("users/{userId:guid}/roles/revoke")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> RevokeRoleAsync(Guid userId, RevokeRoleRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.RevokeRoleAsync(AdministratorActor(), userId, request, cancellationToken));

    [HttpPut("users/{userId:guid}/active")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SetStaffActiveAsync(Guid userId, SetStaffActiveRequest request,
        CancellationToken cancellationToken) =>
        Respond(await service.SetStaffActiveAsync(AdministratorActor(), userId, request, cancellationToken));

    private RoleScope AdministratorActor() =>
        new(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), User.Identity!.Name!, true, []);
}
