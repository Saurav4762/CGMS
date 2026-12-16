using System.Data;
using System.Text.Json.Serialization;
using CGMS.API.Security;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CGMS.API.Services.WorkflowResult;

namespace CGMS.API.Services;

public sealed class AdministrationService(CgmsDbContext database, IPasswordHasher<User> passwords)
{
    internal async Task<WorkflowResult> GetRoles(CancellationToken cancellationToken) =>
        Success(await database.Roles.AsNoTracking().OrderBy(role => role.Name)
            .Select(role => new { role.Id, role.Name }).ToArrayAsync(cancellationToken));

    internal async Task<WorkflowResult> GetDepartments(CancellationToken cancellationToken) =>
        Success(await database.Departments.AsNoTracking().OrderBy(department => department.Name)
            .Select(department => new AdminDepartment(department.Id, department.Name)).ToArrayAsync(cancellationToken));

    internal async Task<WorkflowResult> GetDepartment(Guid departmentId, CancellationToken cancellationToken)
    {
        var department = await database.Departments.Where(item => item.Id == departmentId)
            .Select(item => new AdminDepartment(item.Id, item.Name)).SingleOrDefaultAsync(cancellationToken);
        return department is null ? Missing() : Success(department);
    }

    internal async Task<WorkflowResult> GetUsers(CancellationToken cancellationToken) =>
        Success(await ReadUsers(database).ToArrayAsync(cancellationToken));

    internal async Task<WorkflowResult> GetUser(Guid userId, CancellationToken cancellationToken)
    {
        var user = await ReadUsers(database).SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        return user is null ? Missing() : Success(user);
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

    internal async Task<WorkflowResult> CreateDepartmentAsync(CreateDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return Invalid("Enter a department name of 1 to 200 characters.");
        }

        var pattern = name.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            if (await database.Departments.AnyAsync(department =>
                EF.Functions.ILike(department.Name, pattern, @"\"), cancellationToken))
            {
                return Conflict("A department with that name already exists.");
            }

            var department = new Department { Name = name };
            database.Departments.Add(department);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Created(new AdminDepartment(department.Id, department.Name), department.Id.ToString());
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Departments_Name" })
        {
            return Conflict("A department with that name already exists.");
        }
        catch (Exception exception) when ((exception as PostgresException ?? exception.InnerException as PostgresException)
            is { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            return Conflict("The department directory changed. Try again.");
        }
    }

    internal async Task<WorkflowResult> SetDepartmentAsync(Guid userId, SetDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var user = await database.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null)
        {
            return Missing("That user no longer exists.");
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return Invalid("Choose a valid department.");
        }

        user.DepartmentId = request.DepartmentId;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Missing("That user no longer exists.");
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Success(new { UserId = user.Id, user.DepartmentId });
    }

    internal async Task<WorkflowResult> CreateUserAsync(CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        var normalizedEmail = AccountLogin.NormalizeEmail(email);
        var name = request.DisplayName?.Trim();
        if (normalizedEmail is null || string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return Invalid("Enter a valid email and a name of 1 to 200 characters.");
        }

        if (request.Password is null
            || request.Password.Length is < AccountLogin.MinPasswordLength or > AccountLogin.MaxPasswordLength)
        {
            return Invalid("Use a password of 12 to 1024 characters.");
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return Invalid("Choose a valid department.");
        }

        if (await database.Users.AnyAsync(user =>
            user.NormalizedEmail == normalizedEmail || user.Email.ToUpper() == normalizedEmail, cancellationToken))
        {
            return Conflict("An account with that email already exists.");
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
            return Conflict("An account with that email already exists.");
        }
        catch (DbUpdateException exception) when (DepartmentReferenceChanged(exception))
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Created(new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId, []), user.Id.ToString());
    }

    internal async Task<WorkflowResult> AssignRoleAsync(Guid userId, AssignRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!await database.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            return Missing("That user no longer exists.");
        }

        var roleName = await database.Roles.Where(role => role.Id == request.RoleId)
            .Select(role => role.Name).SingleOrDefaultAsync(cancellationToken);
        if (roleName is null)
        {
            return Invalid("Choose a valid role.");
        }

        if (request.DepartmentId is not null && roleName == RoleNames.SystemAdministrator)
        {
            return Invalid("System Administrator is an organization-wide role.");
        }

        if (!await IsValidDepartmentAsync(database, request.DepartmentId, cancellationToken))
        {
            return Invalid("Choose a valid department.");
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
            return Conflict("This user already has that role at this scope.");
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return Conflict("The user, role, or department changed. Refresh and try again.");
        }

        return Success(new AdminGrant(request.RoleId, roleName, request.DepartmentId));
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
