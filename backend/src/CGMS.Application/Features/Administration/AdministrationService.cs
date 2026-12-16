using CGMS.Application.Features.Authentication;
using System.Data;
using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class AdministrationService(IWorkflowStore database, IPasswordHashService passwords)
{
    public async Task<WorkflowResult> GetRoles(CancellationToken cancellationToken) =>
        Success(await database.Query<Role>().AsNoTracking().OrderBy(role => role.Name)
            .Select(role => new { role.Id, role.Name }).ToArrayAsync(cancellationToken));

    public async Task<WorkflowResult> GetDepartments(CancellationToken cancellationToken) =>
        Success(await database.Query<Department>().AsNoTracking().OrderBy(department => department.Name)
            .Select(department => new AdminDepartment(department.Id, department.Name, department.EscalationContactName,
                department.EscalationContactEmail)).ToArrayAsync(cancellationToken));

    public async Task<WorkflowResult> GetDepartment(Guid departmentId, CancellationToken cancellationToken)
    {
        var department = await database.Query<Department>().Where(item => item.Id == departmentId)
            .Select(item => new AdminDepartment(item.Id, item.Name, item.EscalationContactName,
                item.EscalationContactEmail)).SingleOrDefaultAsync(cancellationToken);
        return department is null ? Missing() : Success(department);
    }

    public async Task<WorkflowResult> GetUsers(CancellationToken cancellationToken) =>
        Success(await ReadUsers(database).ToArrayAsync(cancellationToken));

    public async Task<WorkflowResult> GetUser(Guid userId, CancellationToken cancellationToken)
    {
        var user = await ReadUsers(database).SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        return user is null ? Missing() : Success(user);
    }

    private static IQueryable<AdminUser> ReadUsers(IWorkflowStore database) =>
        from user in database.Query<User>().AsNoTracking()
        orderby user.DisplayName, user.Email
        select new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId,
            (from grant in database.Query<UserRole>()
             join role in database.Query<Role>() on grant.RoleId equals role.Id
             where grant.UserId == user.Id
             orderby role.Name, grant.DepartmentId
             select new AdminGrant(role.Id, role.Name, grant.DepartmentId)).ToList());

    public async Task<WorkflowResult> CreateDepartmentAsync(CreateDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
        {
            return Invalid("Enter a department name of 1 to 200 characters.");
        }

        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        try
        {
            if (await database.DepartmentNameExistsAsync(name, cancellationToken))
            {
                return Conflict("A department with that name already exists.");
            }

            var department = new Department { Name = name };
            database.Add(department);
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Created(new AdminDepartment(department.Id, department.Name, null, null), department.Id.ToString());
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.DepartmentName })
        {
            return Conflict("A department with that name already exists.");
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.SerializationConflict)
        {
            return Conflict("The department directory changed. Try again.");
        }
    }

    public async Task<WorkflowResult> SetDepartmentAsync(Guid userId, SetDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        var user = await database.Query<User>().SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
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
        catch (PersistenceException exception) when (exception.Error == PersistenceError.ConcurrentWrite)
        {
            return Missing("That user no longer exists.");
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.UserDepartment })
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Success(new { UserId = user.Id, user.DepartmentId });
    }

    public async Task<WorkflowResult> CreateUserAsync(CreateUserRequest request,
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

        if (await database.Query<User>().AnyAsync(user =>
            user.NormalizedEmail == normalizedEmail || user.Email.ToUpper() == normalizedEmail, cancellationToken))
        {
            return Conflict("An account with that email already exists.");
        }

        var user = new User
        {
            Email = email!, NormalizedEmail = normalizedEmail, DisplayName = name, DepartmentId = request.DepartmentId
        };
        user.PasswordHash = passwords.Hash(user, request.Password);
        database.Add(user);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.UserEmail })
        {
            return Conflict("An account with that email already exists.");
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference, Constraint: PersistenceConstraint.UserDepartment })
        {
            return Conflict("The selected department changed. Refresh and try again.");
        }

        return Created(new AdminUser(user.Id, user.DisplayName, user.Email, user.IsActive, user.DepartmentId, []), user.Id.ToString());
    }

    public async Task<WorkflowResult> AssignRoleAsync(Guid userId, AssignRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!await database.Query<User>().AnyAsync(user => user.Id == userId, cancellationToken))
        {
            return Missing("That user no longer exists.");
        }

        var roleName = await database.Query<Role>().Where(role => role.Id == request.RoleId)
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

        database.Add(new UserRole
        {
            UserId = userId, RoleId = request.RoleId, DepartmentId = request.DepartmentId
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.UserRole })
        {
            return Conflict("This user already has that role at this scope.");
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.MissingReference })
        {
            return Conflict("The user, role, or department changed. Refresh and try again.");
        }

        return Success(new AdminGrant(request.RoleId, roleName, request.DepartmentId));
    }

    private static async Task<bool> IsValidDepartmentAsync(IWorkflowStore database, Guid? departmentId,
        CancellationToken cancellationToken) => departmentId is null
        || await database.Query<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken);

    public async Task<WorkflowResult> SetEscalationContactAsync(Guid departmentId, EscalationContactRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? "";
        var email = request.Email?.Trim() ?? "";
        if ((name.Length != 0 || email.Length != 0) &&
            (name.Length is 0 or > 200 || name.Contains('\0') || AccountLogin.NormalizeEmail(email) is null))
        {
            return Invalid("Enter a contact name and valid email, or leave both blank to clear the contact.");
        }

        var department = await database.Query<Department>().SingleOrDefaultAsync(item => item.Id == departmentId, cancellationToken);
        if (department is null) return Missing("That department no longer exists.");

        department.EscalationContactName = name.Length == 0 ? null : name;
        department.EscalationContactEmail = email.Length == 0 ? null : email;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.ConcurrentWrite)
        {
            return Conflict("This department contact changed. Refresh the directory and try again.");
        }

        return Success(new AdminDepartment(department.Id, department.Name, department.EscalationContactName,
            department.EscalationContactEmail));
    }

    public sealed record CreateDepartmentRequest(string? Name);
    public sealed record EscalationContactRequest([property: JsonRequired] string? Name, [property: JsonRequired] string? Email);
    public sealed record SetDepartmentRequest([property: JsonRequired] Guid? DepartmentId);
    public sealed record CreateUserRequest(string? DisplayName, string? Email, string? Password, Guid? DepartmentId);
    public sealed record AssignRoleRequest(Guid RoleId, Guid? DepartmentId);
    private sealed record AdminDepartment(Guid Id, string Name, string? EscalationContactName, string? EscalationContactEmail);
    private sealed record AdminUser(Guid Id, string DisplayName, string Email, bool IsActive, Guid? DepartmentId, List<AdminGrant> Roles);
    private sealed record AdminGrant(Guid RoleId, string Name, Guid? DepartmentId);
}
