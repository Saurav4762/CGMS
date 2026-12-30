using CGMS.Application.Common.Models;
using CGMS.Application.Features.Compliance;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace CGMS.API.Controllers;

public abstract class WorkflowController : ControllerBase
{
    private protected RoleScope Scope => HttpContext.Features.Get<RoleScope>()!;

    private protected IActionResult Respond(WorkflowResult result, string? createdRoute = null) => result.Outcome switch
    {
        WorkflowOutcome.Succeeded => Ok(result.Value),
        WorkflowOutcome.Created when createdRoute is not null => Created($"{OrganizationRoute(createdRoute)}/{result.Reference}", result.Value),
        WorkflowOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Value),
        WorkflowOutcome.Invalid => BadRequest(new { result.Error }),
        WorkflowOutcome.Missing => result.Error is null ? NotFound() : NotFound(new { result.Error }),
        WorkflowOutcome.Denied => Forbid(),
        WorkflowOutcome.Conflict => Conflict(new { result.Error }),
        WorkflowOutcome.Retry => Retry(result.Error!),
        _ => throw new InvalidOperationException($"Unexpected workflow outcome: {result.Outcome}")
    };

    private string OrganizationRoute(string route) =>
        HttpContext.RequestServices.GetRequiredService<OrganizationScope>().Slug is { } slug &&
        route.StartsWith("/api/", StringComparison.Ordinal) ? $"/api/org/{slug}{route[4..]}" : route;

    private protected IActionResult Download(WorkflowResult result)
    {
        if (result.Value is not EvidenceDownload evidence) return Respond(result);

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(evidence.Content, "application/octet-stream", evidence.FileName);
    }

    private IActionResult Retry(string error)
    {
        Response.Headers.RetryAfter = "1";
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new { Error = error });
    }
}
