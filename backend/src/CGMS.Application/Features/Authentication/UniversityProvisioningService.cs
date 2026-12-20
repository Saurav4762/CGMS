using System.Data;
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
        if (normalized is null) return null;

        try
        {
            return await ProvisionAsync(issuer, subject, email!.Trim(), normalized, displayName, cancellationToken);
        }
        catch (PersistenceException exception) when (exception.Error == PersistenceError.SerializationConflict ||
            exception is { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.UserEmail or PersistenceConstraint.UniversityIdentity })
        {
            // A concurrent callback can win the insert. Only the same issuer and subject may use that account.
            var winner = await FindLinkedAccountAsync(issuer, subject, cancellationToken);
            return winner is null ? null : await GetEligibleAccountAsync(winner, cancellationToken);
        }
    }

    private async Task<CurrentAccount?> ProvisionAsync(string issuer, string subject, string email, string normalized,
        string? displayName, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        var existing = await FindLinkedAccountAsync(issuer, subject, cancellationToken);
        if (existing is not null) return await GetEligibleAccountAsync(existing, cancellationToken);
        if (await AccountLogin.EmailExistsAsync(database, normalized, cancellationToken)) return null;
        var roleId = await database.Query<Role>().Where(role => role.Name == RoleNames.Filer)
            .Select(role => (Guid?)role.Id).SingleOrDefaultAsync(cancellationToken);
        if (roleId is null) return null;

        var name = displayName?.Trim();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalized,
            DisplayName = name is { Length: > 0 and <= 200 } && !name.Contains('\0') ? name : email,
            UniversityIssuer = issuer,
            UniversitySubject = subject
        };
        database.Add(user);
        database.Add(new UserRole { UserId = user.Id, RoleId = roleId.Value });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
