using System.Security.Cryptography;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Grievances;

internal static class FilerGrievanceEndpoints
{
    public static void MapFilerGrievances(this WebApplication app)
    {
        var grievances = app.MapGroup("/api/grievances").RequireAuthorization();
        grievances.AddEndpointFilter((context, next) => RoleScopeFilter.InvokeAsync(context, next, RoleNames.Filer));
        grievances.MapGet("", GetCasesAsync);
        grievances.MapGet("/{reference}", GetCaseAsync);
        grievances.MapPost("", SubmitAsync)
            .WithMetadata(new RequestSizeLimitAttribute(36_864))
            .AddEndpointFilter<CsrfValidationFilter>();
    }

    private static IQueryable<Grievance> OwnCases(CgmsDbContext database, Guid filerId) =>
        database.Grievances.AsNoTracking().Where(grievance => grievance.FilerId == filerId);

    private static async Task<IResult> GetCasesAsync(HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var scope = context.Features.Get<RoleScope>()!;
        var cases = await OwnCases(database, scope.UserId).OrderByDescending(item => item.SubmittedAt).ThenBy(item => item.Reference)
            .Select(item => new CaseSummary(item.Reference, item.Subject, PublicStatus(item.Status), item.SubmittedAt))
            .ToArrayAsync(cancellationToken);
        var departments = await database.Departments.AsNoTracking()
            .Where(department => scope.OrganizationWide || scope.DepartmentIds.Contains(department.Id))
            .OrderBy(department => department.Name).Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);
        return TypedResults.Ok(new { Cases = cases, Departments = departments, AllowsUnassigned = scope.OrganizationWide });
    }

    private static async Task<IResult> GetCaseAsync(string reference, HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var filerId = context.Features.Get<RoleScope>()!.UserId;
        var normalized = reference.Trim().ToUpperInvariant();
        var item = await ReadDetailsAsync(database, OwnCases(database, filerId).Where(grievance => grievance.Reference == normalized),
            cancellationToken);
        return item is null ? TypedResults.NotFound(new { Error = "Case reference not found." }) : Results.Ok(item);
    }

    private static async Task<IResult> SubmitAsync(SubmitRequest request, HttpContext context, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        if (request.SubmissionId == Guid.Empty)
        {
            return TypedResults.BadRequest(new { Error = "A submission ID is required." });
        }

        var scope = context.Features.Get<RoleScope>()!;
        var caseId = SubmissionCaseId(scope.UserId, request.SubmissionId);
        var priorSubmission = OwnCases(database, scope.UserId).Where(item => item.Id == caseId);
        var existing = await ReadDetailsAsync(database, priorSubmission, cancellationToken);
        if (existing is not null)
        {
            return TypedResults.Ok(existing);
        }

        var subject = request.Subject?.Trim();
        var description = request.Description?.Trim();
        var category = request.Category?.Trim();
        if (string.IsNullOrEmpty(subject) || subject.Length > 250 || subject.Contains('\0'))
        {
            return TypedResults.BadRequest(new { Error = "Enter a subject of 1 to 250 characters." });
        }

        if (string.IsNullOrEmpty(description) || description.Length > 5_000 || description.Contains('\0'))
        {
            return TypedResults.BadRequest(new { Error = "Enter a description of 1 to 5,000 characters." });
        }

        if (category?.Length > 100 || category?.Contains('\0') == true)
        {
            return TypedResults.BadRequest(new { Error = "Use 100 characters or fewer for the category." });
        }

        if (request.DepartmentId is Guid departmentId)
        {
            if (!scope.Includes(departmentId))
            {
                return TypedResults.Forbid();
            }

            if (!await database.Departments.AnyAsync(department => department.Id == departmentId, cancellationToken))
            {
                return TypedResults.BadRequest(new { Error = "Choose a valid department." });
            }
        }
        else if (!scope.OrganizationWide)
        {
            return TypedResults.BadRequest(new { Error = "Choose a department from your filer role grants." });
        }

        var grievance = new Grievance
        {
            Id = caseId,
            FilerId = scope.UserId,
            DepartmentId = request.DepartmentId,
            Reference = NewReference(),
            Subject = subject,
            Description = description,
            Category = string.IsNullOrEmpty(category) ? null : category
        };
        database.Grievances.Add(grievance);
        var audit = WorkflowAudit.Grievance(database, context, "Grievance submitted", grievance.Reference,
            new("Status", "Submitted"), new("Department ID", grievance.DepartmentId?.ToString() ?? "Unassigned"));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                var receipt = new CaseDetails(grievance.Reference, grievance.Subject, grievance.Description,
                    grievance.Category, PublicStatus(grievance.Status), grievance.SubmittedAt, grievance.ClosedAt, null);
                return TypedResults.Created($"/api/grievances/{grievance.Reference}", receipt);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Grievances_Reference" })
            {
                grievance.Reference = NewReference();
                audit.Reference = grievance.Reference;
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_Grievances" })
            {
                existing = await ReadDetailsAsync(database, priorSubmission, cancellationToken);
                return existing is null
                    ? TypedResults.Conflict(new { Error = "Couldn’t save this grievance. Start a new submission and try again." })
                    : Results.Ok(existing);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_Grievances_Departments_DepartmentId" })
            {
                return TypedResults.Conflict(new { Error = "The department changed. Refresh and try again." });
            }
        }

        context.Response.Headers.RetryAfter = "1";
        return TypedResults.Json(new { Error = "Couldn’t allocate a case reference. Try again." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    private static Task<CaseDetails?> ReadDetailsAsync(CgmsDbContext database, IQueryable<Grievance> query,
        CancellationToken cancellationToken) =>
        query.Select(item => new CaseDetails(item.Reference, item.Subject, item.Description,
            item.Category, PublicStatus(item.Status), item.SubmittedAt, item.ClosedAt,
            database.GrievanceOutcomePublications.Where(publication => publication.GrievanceId == item.Id)
                .Select(publication => new SharedOutcome(publication.Message, publication.SharedAt)).FirstOrDefault()))
            .SingleOrDefaultAsync(cancellationToken);

    private static string NewReference()
    {
        var value = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        return $"GRV-{value[..8]}-{value[8..]}";
    }

    private static Guid SubmissionCaseId(Guid filerId, Guid submissionId)
    {
        Span<byte> input = stackalloc byte[32];
        filerId.TryWriteBytes(input);
        submissionId.TryWriteBytes(input[16..]);
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(input, digest);
        return new Guid(digest[..16]);
    }

    private static string PublicStatus(GrievanceStatus status) => status switch
    {
        GrievanceStatus.Submitted => "Submitted",
        GrievanceStatus.Acknowledged => "Acknowledged",
        GrievanceStatus.Resolved => "Resolved",
        GrievanceStatus.Closed => "Closed",
        _ => "Under review"
    };

    private sealed record SubmitRequest(Guid SubmissionId, string? Subject, string? Description, string? Category,
        Guid? DepartmentId);
    private sealed record CaseSummary(string Reference, string Subject, string Status, DateTimeOffset SubmittedAt);
    private sealed record CaseDetails(string Reference, string Subject, string Description, string? Category, string Status,
        DateTimeOffset SubmittedAt, DateTimeOffset? ClosedAt, SharedOutcome? Outcome);
}
