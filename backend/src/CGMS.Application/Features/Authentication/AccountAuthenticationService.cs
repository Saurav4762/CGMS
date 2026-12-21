using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class AccountAuthenticationService(IWorkflowStore database, AccountLogin login)
{
    public async Task<CurrentAccount?> AuthenticateAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        var user = await login.VerifyAsync(database, email, password, cancellationToken);
        return user is null ? null : await GetCurrentAccountAsync(user.Id, user.DisplayName, user.Email, cancellationToken, user.IsSuperAdmin);
    }

    public async Task<CurrentAccount?> GetActiveAccountAsync(Guid id, string? universityIssuer, CancellationToken cancellationToken)
    {
        if (universityIssuer is null)
        {
            var superAdmin = await database.Query<SuperAdminAccount>().AsNoTracking()
                .SingleOrDefaultAsync(account => account.Id == id && account.IsActive, cancellationToken);
            if (superAdmin is not null)
                return new(superAdmin.Id, superAdmin.DisplayName, superAdmin.Email, [new(RoleNames.SuperAdmin, null)]);
        }

        var user = await database.Query<User>().AsNoTracking()
            .Where(account => account.Id == id && account.IsActive && (universityIssuer == null
                ? account.PasswordHash != null : account.UniversityIssuer == universityIssuer && account.UniversitySubject != null))
            .Select(account => new { account.DisplayName, account.Email }).SingleOrDefaultAsync(cancellationToken);
        if (user is null) return null;
        var account = await GetCurrentAccountAsync(id, user.DisplayName, user.Email, cancellationToken);
        return universityIssuer is null || account.Roles.Any(grant => grant.Role == RoleNames.Filer) ? account : null;
    }

    public async Task<CurrentAccount> GetCurrentAccountAsync(Guid id, string displayName, string? email,
        CancellationToken cancellationToken, bool isSuperAdmin = false) =>
        new(id, displayName, email, isSuperAdmin ? [new(RoleNames.SuperAdmin, null)] : await GetGrantsAsync(id, cancellationToken));

    public Task<RoleGrant[]> GetGrantsAsync(Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.Query<UserRole>()
         join role in database.Query<Role>() on grant.RoleId equals role.Id
         where grant.UserId == userId && role.Name != RoleNames.SuperAdmin
         orderby role.Name, grant.DepartmentId
         select new RoleGrant(role.Name, grant.DepartmentId)).ToArrayAsync(cancellationToken);
}

public sealed record SignInRequest(string? Email, string? Password);
public sealed record CurrentAccount(Guid Id, string DisplayName, string? Email, RoleGrant[] Roles);
public sealed record RoleGrant(string Role, Guid? DepartmentId);
