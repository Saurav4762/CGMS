using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class AccountAuthenticationService(IWorkflowStore database, AccountLogin login)
{
    public async Task<CurrentAccount?> AuthenticateAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        var user = await login.VerifyAsync(database, email, password, cancellationToken);
        return user is null ? null : await GetCurrentAccountAsync(user.Id, user.DisplayName, user.Email, cancellationToken);
    }

    public async Task<CurrentAccount?> GetActiveAccountAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await database.Query<User>().AsNoTracking()
            .Where(account => account.Id == id && account.IsActive && account.PasswordHash != null)
            .Select(account => new { account.DisplayName, account.Email }).SingleOrDefaultAsync(cancellationToken);
        return user is null ? null : await GetCurrentAccountAsync(id, user.DisplayName, user.Email, cancellationToken);
    }

    public async Task<CurrentAccount> GetCurrentAccountAsync(Guid id, string displayName, string? email,
        CancellationToken cancellationToken) => new(id, displayName, email, await GetGrantsAsync(id, cancellationToken));

    public Task<RoleGrant[]> GetGrantsAsync(Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.Query<UserRole>()
         join role in database.Query<Role>() on grant.RoleId equals role.Id
         where grant.UserId == userId
         orderby role.Name, grant.DepartmentId
         select new RoleGrant(role.Name, grant.DepartmentId)).ToArrayAsync(cancellationToken);
}

public sealed record SignInRequest(string? Email, string? Password);
public sealed record CurrentAccount(Guid Id, string DisplayName, string? Email, RoleGrant[] Roles);
public sealed record RoleGrant(string Role, Guid? DepartmentId);
