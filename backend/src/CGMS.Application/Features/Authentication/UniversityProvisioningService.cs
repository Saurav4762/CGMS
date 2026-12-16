using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class UniversityProvisioningService(IWorkflowStore database, AccountAuthenticationService authentication)
{
    public async Task<CurrentAccount?> SignInAsync(string issuer, string subject, string? email, string? displayName,
        CancellationToken cancellationToken)
    {
        var existing = await FindLinkedAccountAsync(issuer, subject, cancellationToken);
        if (existing is not null) return await GetEligibleAccountAsync(existing, cancellationToken);

        var normalized = AccountLogin.NormalizeEmail(email);
        if (normalized is null || await database.Query<User>().AnyAsync(user =>
                user.NormalizedEmail == normalized || user.Email.ToUpper() == normalized, cancellationToken))
            return null;

        var roleId = await database.Query<Role>().Where(role => role.Name == RoleNames.Filer)
            .Select(role => (Guid?)role.Id).SingleOrDefaultAsync(cancellationToken);
        if (roleId is null) return null;

        var name = displayName?.Trim();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email!.Trim(),
            NormalizedEmail = normalized,
            DisplayName = name is { Length: > 0 and <= 200 } && !name.Contains('\0') ? name : email!.Trim(),
            UniversityIssuer = issuer,
            UniversitySubject = subject
        };
        database.Add(user);
        database.Add(new UserRole { UserId = user.Id, RoleId = roleId.Value });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.UserEmail or PersistenceConstraint.UniversityIdentity })
        {
            // A concurrent callback can win the insert. Only the same issuer and subject may use that account.
            var winner = await FindLinkedAccountAsync(issuer, subject, cancellationToken);
            return winner is null ? null : await GetEligibleAccountAsync(winner, cancellationToken);
        }
        return await GetEligibleAccountAsync(user, cancellationToken);
    }

    private Task<User?> FindLinkedAccountAsync(string issuer, string subject, CancellationToken cancellationToken) =>
        database.Query<User>().AsNoTracking().SingleOrDefaultAsync(user =>
            user.UniversityIssuer == issuer && user.UniversitySubject == subject, cancellationToken);

    private async Task<CurrentAccount?> GetEligibleAccountAsync(User user, CancellationToken cancellationToken)
    {
        if (!user.IsActive) return null;
        var account = await authentication.GetCurrentAccountAsync(user.Id, user.DisplayName, user.Email, cancellationToken);
        return account.Roles.Any(grant => grant.Role == RoleNames.Filer) ? account : null;
    }
}
