using System.Data;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Administration;

public sealed class AdminBootstrapService(IWorkflowStore database, IPasswordHashService passwords)
{
    public async Task<Preparation> PrepareAsync(string email, string displayName, CancellationToken cancellationToken = default)
    {
        email = email.Trim();
        displayName = displayName.Trim();
        var normalizedEmail = AccountLogin.NormalizeEmail(email);
        if (normalizedEmail is null || displayName.Length is 0 or > 200)
            return new(null, "Provide a valid email and a display name of 1 to 200 characters.");

        var roleId = await database.Query<Role>().Where(role => role.Name == RoleNames.SystemAdministrator)
            .Select(role => (Guid?)role.Id).SingleOrDefaultAsync(cancellationToken);
        if (roleId is null)
            return new(null, "The SystemAdministrator role is missing. Apply the CGMS migrations first.");

        if (await AdministratorGrants(roleId.Value).AnyAsync(cancellationToken))
            return new(null, "A system administrator is already assigned.");

        return new(new(email, normalizedEmail, displayName, roleId.Value), null);
    }

    public async Task<string?> CreateAsync(AdminAccount account, string password, CancellationToken cancellationToken = default)
    {
        if (!IsValidPassword(password)) return "Use a password of 12 to 1024 characters.";

        var user = new User { Email = account.Email, NormalizedEmail = account.NormalizedEmail, DisplayName = account.DisplayName };
        user.PasswordHash = passwords.Hash(user, password);

        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        try
        {
            if (await AdministratorGrants(account.RoleId).AnyAsync(cancellationToken))
                return "A system administrator is already assigned.";

            if (await database.Query<User>().AnyAsync(user => user.NormalizedEmail == account.NormalizedEmail ||
                    user.Email.ToUpper() == account.NormalizedEmail, cancellationToken))
                return "An account with that email already exists.";

            database.Add(user);
            database.Add(new UserRole { UserId = user.Id, RoleId = account.RoleId });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (PersistenceException exception) when (exception.Error is PersistenceError.SerializationConflict or PersistenceError.Duplicate)
        {
            return "The account or role assignments changed during setup. Run the command again to check.";
        }
    }

    public static bool IsValidPassword(string? password) =>
        password?.Length is >= AccountLogin.MinPasswordLength and <= AccountLogin.MaxPasswordLength;

    private IQueryable<UserRole> AdministratorGrants(Guid roleId) =>
        database.Query<UserRole>().Where(grant => grant.RoleId == roleId && grant.DepartmentId == null);

    public sealed record AdminAccount(string Email, string NormalizedEmail, string DisplayName, Guid RoleId);
    public sealed record Preparation(AdminAccount? Account, string? Error);
}
