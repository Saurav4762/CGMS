using System.Data;
using System.Text.Json.Serialization;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Security;

internal static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(
            policy => policy.RequireRole(RoleNames.SystemAdministrator));
        admin.AddEndpointFilter((context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return next(context);
        });
        admin.MapGet("/reporting", AdminReporting.GetAsync);
        admin.MapGet("/audit-log", WorkflowAudit.ReadAsync);
        admin.MapGet("/roles", async (CgmsDbContext database, CancellationToken cancellationToken) =>
            TypedResults.Ok(await database.Roles.AsNoTracking().OrderBy(role => role.Name)
                .Select(role => new { role.Id, role.Name }).ToArrayAsync(cancellationToken)));
        admin.MapGet("/departments", async (CgmsDbContext database, CancellationToken cancellationToken) =>
            TypedResults.Ok(await database.Departments.AsNoTracking().OrderBy(department => department.Name)
                .Select(department => new AdminDepartment(department.Id, department.Name)).ToArrayAsync(cancellationToken)));
        admin.MapGet("/departments/{departmentId:guid}", async (
            Guid departmentId, CgmsDbContext database, CancellationToken cancellationToken) =>
        {
            var department = await database.Departments.Where(item => item.Id == departmentId)
                .Select(item => new AdminDepartment(item.Id, item.Name)).SingleOrDefaultAsync(cancellationToken);
            return department is null ? Results.NotFound() : Results.Ok(department);
        });
        admin.MapGet("/users", async (CgmsDbContext database, CancellationToken cancellationToken) =>
            TypedResults.Ok(await ReadUsers(database).ToArrayAsync(cancellationToken)));
        admin.MapGet("/users/{userId:guid}", async (Guid userId, CgmsDbContext database, CancellationToken cancellationToken) =>
        {
            var user = await ReadUsers(database).SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
            return user is null ? Results.NotFound() : Results.Ok(user);
        });

        var writes = admin.MapGroup("");
        writes.WithMetadata(new RequestSizeLimitAttribute(8192));
        writes.AddEndpointFilter<CsrfValidationFilter>();
        writes.MapPost("/users", CreateUserAsync);
        writes.MapPost("/departments", CreateDepartmentAsync);
        writes.MapPut("/users/{userId:guid}/department", SetDepartmentAsync);
        writes.MapPost("/users/{userId:guid}/roles", AssignRoleAsync);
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

    private static async Task<IResult> CreateDepartmentAsync(CreateDepartmentRequest request, CgmsDbContext database,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return TypedResults.BadRequest(new { Error = "Enter a department name of 1 to 200 characters." });
        }

        var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            if (await database.Departments.AnyAsync(department =>
                EF.Functions.ILike(department.Name, pattern, @"\"), cancellationToken))
            {
                return TypedResults.Conflict(new { Error = "A department with that name already exists." });
            }

            var department = new Department { Name = name };
            database.Departments.Add(department);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return TypedResults.Created($"/api/admin/departments/{department.Id}",
                new AdminDepartment(department.Id, department.Name));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Departments_Name" })
        {
            return TypedResults.Conflict(new { Error = "A department with that name already exists." });
        }
        catch (Exception exception) when ((exception as PostgresException ?? exception.InnerException as PostgresException)
            is { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            return TypedResults.Conflict(new { Error = "The department directory changed. Try again." });
        }
    }

    private static async Task<IResult> SetDepartmentAsync(Guid userId, SetDepartmentRequest request,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        var user = await database.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return TypedResults.NotFound(new { Error = "That user no longer exists." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return TypedResults.BadRequest(new { Error = "Choose a valid department." });
        }

        user.DepartmentId = request.DepartmentId;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.NotFound(new { Error = "That user no longer exists." });
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return TypedResults.Conflict(new { Error = "The selected department changed. Refresh and try again." });
        }

        return TypedResults.Ok(new { UserId = user.Id, user.DepartmentId });
    }

    private static async Task<IResult> CreateUserAsync(CreateUserRequest request, CgmsDbContext database,
        IPasswordHasher<User> passwords, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        var normalizedEmail = AccountLogin.NormalizeEmail(email);
        var name = request.DisplayName?.Trim();
        if (normalizedEmail is null || string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return TypedResults.BadRequest(new { Error = "Enter a valid email and a name of 1 to 200 characters." });
        }

        if (request.Password is null
            || request.Password.Length is < AccountLogin.MinPasswordLength or > AccountLogin.MaxPasswordLength)
        {
            return TypedResults.BadRequest(new { Error = "Use a password of 12 to 1024 characters." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return TypedResults.BadRequest(new { Error = "Choose a valid department." });
        }

        if (await database.Users.AnyAsync(user =>
            user.NormalizedEmail == normalizedEmail || user.Email.ToUpper() == normalizedEmail, cancellationToken))
        {
            return TypedResults.Conflict(new { Error = "An account with that email already exists." });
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
            return TypedResults.Conflict(new { Error = "An account with that email already exists." });
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return TypedResults.Conflict(new { Error = "The selected department changed. Refresh and try again." });
        }

        return TypedResults.Created($"/api/admin/users/{user.Id}",
            new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId, []));
    }

    private static async Task<IResult> AssignRoleAsync(Guid userId, AssignRoleRequest request,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        if (!await database.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            return TypedResults.NotFound(new { Error = "That user no longer exists." });
        }

        var roleName = await database.Roles.Where(role => role.Id == request.RoleId)
            .Select(role => role.Name).SingleOrDefaultAsync(cancellationToken);
        if (roleName is null)
        {
            return TypedResults.BadRequest(new { Error = "Choose a valid role." });
        }

        if (request.DepartmentId is not null && roleName == RoleNames.SystemAdministrator)
        {
            return TypedResults.BadRequest(new { Error = "System Administrator is an organization-wide role." });
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return TypedResults.BadRequest(new { Error = "Choose a valid department." });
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
            return TypedResults.Conflict(new { Error = "This user already has that role at this scope." });
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return TypedResults.Conflict(new { Error = "The user, role, or department changed. Refresh and try again." });
        }

        return TypedResults.Ok(new AdminGrant(request.RoleId, roleName, request.DepartmentId));
    }

    private static async Task<bool> IsValidDepartmentAsync(CgmsDbContext database, Guid? departmentId,
        CancellationToken cancellationToken) => departmentId is null
        || await database.Departments.AnyAsync(department => department.Id == departmentId, cancellationToken);

    private static bool DepartmentReferenceChanged(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.ForeignKeyViolation, ConstraintName: "FK_Users_Departments_DepartmentId" };

    private sealed record CreateDepartmentRequest(string? Name);
    private sealed record SetDepartmentRequest([property: JsonRequired] Guid? DepartmentId);
    private sealed record CreateUserRequest(string? DisplayName, string? Email, string? Password, Guid? DepartmentId);
    private sealed record AssignRoleRequest(Guid RoleId, Guid? DepartmentId);
    private sealed record AdminDepartment(Guid Id, string Name);
    private sealed record AdminUser(Guid Id, string DisplayName, string Email, bool IsActive, Guid? DepartmentId, List<AdminGrant> Roles);
    private sealed record AdminGrant(Guid RoleId, string Name, Guid? DepartmentId);
}
