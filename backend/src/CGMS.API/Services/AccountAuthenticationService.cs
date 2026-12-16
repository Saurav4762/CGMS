using System.Security.Claims;
using CGMS.API.Security;
using CGMS.Infrastructure.Persistence;

namespace CGMS.API.Services;

public sealed class AccountAuthenticationService(CgmsDbContext database, AccountLogin login, AccountSession session)
{
    internal async Task<ClaimsPrincipal?> AuthenticateAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        var user = await login.VerifyAsync(database, email, password, cancellationToken);
        if (user is null) return null;

        var grants = await session.GetGrantsAsync(user.Id, cancellationToken);
        return AccountSession.CreatePrincipal(user, grants);
    }

    internal async Task<CurrentAccount> GetCurrentAccountAsync(Guid id, string displayName, string? email,
        CancellationToken cancellationToken) => new(id, displayName, email, await session.GetGrantsAsync(id, cancellationToken));

    internal sealed record CurrentAccount(Guid Id, string DisplayName, string? Email, RoleGrant[] Roles);
}
