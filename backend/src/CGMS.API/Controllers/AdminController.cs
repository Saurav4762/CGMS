using System.Data;
using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = RoleNames.SystemAdministrator)]
[ResponseCache(NoStore = true)]
public sealed class AdminController(CgmsDbContext database) : ControllerBase
{
    [HttpGet("reporting")]
    public Task<IActionResult> GetReporting([FromQuery] DateOnly asOf, [FromQuery] string? department,
        [FromQuery] string? deadlines, [FromQuery] int? page, CancellationToken cancellationToken) =>
        AdminReporting.GetAsync(asOf, department, deadlines, page, database, cancellationToken);

    [HttpGet("audit-log")]
    public Task<IActionResult> GetAuditLog([FromQuery] string? workflow, [FromQuery] string? reference, [FromQuery] long? before,
        CancellationToken cancellationToken) =>
        WorkflowAudit.ReadAsync(workflow, reference, before, database, cancellationToken);

    [HttpGet("roles")]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken) =>
        Ok(await database.Roles.AsNoTracking().OrderBy(role => role.Name)
            .Select(role => new { role.Id, role.Name }).ToArrayAsync(cancellationToken));

    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments(CancellationToken cancellationToken) =>
        Ok(await database.Departments.AsNoTracking().OrderBy(department => department.Name)
            .Select(department => new AdminDepartment(department.Id, department.Name)).ToArrayAsync(cancellationToken));

    [HttpGet("departments/{departmentId:guid}")]
    public async Task<IActionResult> GetDepartment(Guid departmentId, CancellationToken cancellationToken)
    {
        var department = await database.Departments.Where(item => item.Id == departmentId)
            .Select(item => new AdminDepartment(item.Id, item.Name)).SingleOrDefaultAsync(cancellationToken);
        return department is null ? NotFound() : Ok(department);
    }

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(CancellationToken cancellationToken) =>
        Ok(await ReadUsers(database).ToArrayAsync(cancellationToken));

    [HttpGet("users/{userId:guid}")]
    public async Task<IActionResult> GetUser(Guid userId, CancellationToken cancellationToken)
    {
        var user = await ReadUsers(database).SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    private static IQueryable<AdminUser> ReadUsers(CgmsDbContext database) =>
        from user in database.Users.AsNoTracking()
        orderby user.DisplayName, user.Email
        select new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId,
            (from grant in database.UserRoles
             join role in database.Roles on grant.RoleId equals role.Id
             where grant.UserId == user.Id
             orderby role.Name, grant.DepartmentId
             select new AdminGrant(role.Id, role.Name, grant.DepartmentId)).ToList());

    [HttpPost("departments")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CreateDepartmentAsync(CreateDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return BadRequest(new { Error = "Enter a department name of 1 to 200 characters." });
        }

        var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            if (await database.Departments.AnyAsync(department =>
                EF.Functions.ILike(department.Name, pattern, @"\"), cancellationToken))
            {
                return Conflict(new { Error = "A department with that name already exists." });
            }

            var department = new Department { Name = name };
            database.Departments.Add(department);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Created($"/api/admin/departments/{department.Id}",
                new AdminDepartment(department.Id, department.Name));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Departments_Name" })
        {
            return Conflict(new { Error = "A department with that name already exists." });
        }
        catch (Exception exception) when ((exception as PostgresException ?? exception.InnerException as PostgresException)
            is { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            return Conflict(new { Error = "The department directory changed. Try again." });
        }
    }

    [HttpPut("users/{userId:guid}/department")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> SetDepartmentAsync(Guid userId, SetDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var user = await database.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return NotFound(new { Error = "That user no longer exists." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return BadRequest(new { Error = "Choose a valid department." });
        }

        user.DepartmentId = request.DepartmentId;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return NotFound(new { Error = "That user no longer exists." });
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return Conflict(new { Error = "The selected department changed. Refresh and try again." });
        }

        return Ok(new { UserId = user.Id, user.DepartmentId });
    }

    [HttpPost("users")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> CreateUserAsync(CreateUserRequest request, [FromServices] IPasswordHasher<User> passwords,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        var normalizedEmail = AccountLogin.NormalizeEmail(email);
        var name = request.DisplayName?.Trim();
        if (normalizedEmail is null || string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return BadRequest(new { Error = "Enter a valid email and a name of 1 to 200 characters." });
        }

        if (request.Password is null
            || request.Password.Length is < AccountLogin.MinPasswordLength or > AccountLogin.MaxPasswordLength)
        {
            return BadRequest(new { Error = "Use a password of 12 to 1024 characters." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return BadRequest(new { Error = "Choose a valid department." });
        }

        if (await database.Users.AnyAsync(user =>
            user.NormalizedEmail == normalizedEmail || user.Email.ToUpper() == normalizedEmail, cancellationToken))
        {
            return Conflict(new { Error = "An account with that email already exists." });
        }

        var user = new User
        {
            Email = email!, NormalizedEmail = normalizedEmail, DisplayName = name, DepartmentId = request.DepartmentId
        };
        user.PasswordHash = passwords.HashPassword(user, request.Password);
        database.Users.Add(user);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Users_Email" or "IX_Users_NormalizedEmail" })
        {
            return Conflict(new { Error = "An account with that email already exists." });
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return Conflict(new { Error = "The selected department changed. Refresh and try again." });
        }

        return Created($"/api/admin/users/{user.Id}",
            new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId, []));
    }

    [HttpPost("users/{userId:guid}/roles")]
    [RequestSizeLimit(8_192)]
    [ValidateCsrf]
    public async Task<IActionResult> AssignRoleAsync(Guid userId, AssignRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!await database.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            return NotFound(new { Error = "That user no longer exists." });
        }

        var roleName = await database.Roles.Where(role => role.Id == request.RoleId)
            .Select(role => role.Name).SingleOrDefaultAsync(cancellationToken);
        if (roleName is null)
        {
            return BadRequest(new { Error = "Choose a valid role." });
        }

        if (request.DepartmentId is not null && roleName == RoleNames.SystemAdministrator)
        {
            return BadRequest(new { Error = "System Administrator is an organization-wide role." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return BadRequest(new { Error = "Choose a valid department." });
        }

        database.UserRoles.Add(new UserRole
        {
            UserId = userId, RoleId = request.RoleId, DepartmentId = request.DepartmentId
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "IX_UserRoles_UserId_RoleId" or "IX_UserRoles_UserId_RoleId_DepartmentId" })
        {
            return Conflict(new { Error = "This user already has that role at this scope." });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return Conflict(new { Error = "The user, role, or department changed. Refresh and try again." });
        }

        return Ok(new AdminGrant(request.RoleId, roleName, request.DepartmentId));
    }

    private static async Task<bool> IsValidDepartmentAsync(CgmsDbContext database, Guid? departmentId,
        CancellationToken cancellationToken) => departmentId is null
        || await database.Departments.AnyAsync(department => department.Id == departmentId, cancellationToken);

    private static bool DepartmentReferenceChanged(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_Users_Departments_DepartmentId" };

    public sealed record CreateDepartmentRequest(string? Name);
    public sealed record SetDepartmentRequest([property: JsonRequired] Guid? DepartmentId);
    public sealed record CreateUserRequest(string? DisplayName, string? Email, string? Password, Guid? DepartmentId);
    public sealed record AssignRoleRequest(Guid RoleId, Guid? DepartmentId);
    private sealed record AdminDepartment(Guid Id, string Name);
    private sealed record AdminUser(Guid Id, string DisplayName, string Email, bool IsActive, Guid? DepartmentId, List<AdminGrant> Roles);
    private sealed record AdminGrant(Guid RoleId, string Name, Guid? DepartmentId);
}
