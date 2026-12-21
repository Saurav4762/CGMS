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

        if (await database.Query<SuperAdminAccount>().AnyAsync(cancellationToken))
            return new(null, "A Super Admin is already assigned.");

        return new(new(email, normalizedEmail, displayName), null);
    }

    public async Task<string?> CreateAsync(AdminAccount account, string password, CancellationToken cancellationToken = default)
    {
        if (!AccountLogin.IsValidPassword(password)) return AccountLogin.PasswordLengthError;

        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        try
        {
            if (await database.Query<SuperAdminAccount>().AnyAsync(cancellationToken))
                return "A Super Admin is already assigned.";

            if (await AccountLogin.EmailExistsAsync(database, account.NormalizedEmail, cancellationToken))
                return "An account with that email already exists.";

            database.Add(new SuperAdminAccount
            {
                Id = Guid.NewGuid(), Email = account.Email, NormalizedEmail = account.NormalizedEmail,
                DisplayName = account.DisplayName, PasswordHash = passwords.Hash(password)
            });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (PersistenceException exception) when (exception.Error is PersistenceError.SerializationConflict or PersistenceError.Duplicate)
        {
            return "The account or role assignments changed during setup. Run the command again to check.";
        }
    }

    public sealed record AdminAccount(string Email, string NormalizedEmail, string DisplayName);
    public sealed record Preparation(AdminAccount? Account, string? Error);
}
