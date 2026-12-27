using CGMS.API.Security;
using CGMS.Application.Features.Administration;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/admin/student-roster")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
[ResponseCache(NoStore = true)]
public sealed class StudentRosterController(StudentRosterService roster) : WorkflowController
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Respond(await roster.ListAsync(cancellationToken));

    [HttpGet("faculties")]
    public IActionResult ListFaculties() => Ok(StudentRosterService.Faculties);

    [HttpPost("import")]
    [ValidateCsrf]
    [RequestSizeLimit(16_777_216)]
    public async Task<IActionResult> Import(StudentRosterService.CreateRequest[] rows, CancellationToken cancellationToken) =>
        Respond(await roster.ImportAsync(rows, cancellationToken));

    [HttpPut("{id:guid}")]
    [ValidateCsrf]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> Edit(Guid id, StudentRosterService.CreateRequest request, CancellationToken token) =>
        Respond(await roster.ChangeAsync(id, request, token));

    [HttpPost("{id:guid}/remove")]
    [ValidateCsrf]
    public async Task<IActionResult> Remove(Guid id, CancellationToken token) =>
        Respond(await roster.ChangeAsync(id, null, token));

    [HttpPost]
    [ValidateCsrf]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> Add(StudentRosterService.CreateRequest request, CancellationToken cancellationToken) =>
        Respond(await roster.AddAsync(request, cancellationToken));
}
