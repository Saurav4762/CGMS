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
    private CGMS.Application.Common.Models.RoleScope Actor =>
        new(Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value), User.Identity!.Name!, true, []);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken cancellationToken, [FromQuery] bool archived = false) =>
        Respond(await roster.ListAsync(cancellationToken, archived));

    [HttpPost("{id:guid}/restore")]
    [ValidateCsrf]
    public async Task<IActionResult> Restore(Guid id, CancellationToken token) =>
        Respond(await roster.RestoreAsync(Actor, id, token));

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
        Respond(await roster.ChangeAsync(Actor, id, request, token));

    [HttpPost("{id:guid}/remove")]
    [ValidateCsrf]
    public async Task<IActionResult> Remove(Guid id, CancellationToken token) =>
        Respond(await roster.ChangeAsync(Actor, id, null, token));

    [HttpPost]
    [ValidateCsrf]
    [RequestSizeLimit(8_192)]
    public async Task<IActionResult> Add(StudentRosterService.CreateRequest request, CancellationToken cancellationToken) =>
        Respond(await roster.AddAsync(request, cancellationToken));
}
