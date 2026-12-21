using System.Diagnostics.CodeAnalysis;
using System.Net.Mail;
using System.Security.Cryptography;
using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class AccountLogin(IPasswordHashService passwords)
{
    public const int MaxEmailLength = 254;
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 1024;

    public static string PasswordLengthError => $"Use a password of {MinPasswordLength} to {MaxPasswordLength} characters.";

    public static bool IsValidPassword([NotNullWhen(true)] string? password) =>
        password?.Length is >= MinPasswordLength and <= MaxPasswordLength;

    private readonly string _dummyHash = passwords.Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public static string? NormalizeEmail(string? input)
    {
        var email = input?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > MaxEmailLength
            || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
        {
            return null;
        }

        return email.ToUpperInvariant();
    }

    internal async Task<PasswordAccount?> VerifyAsync(IWorkflowStore database, string? email, string? password,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail is null || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
        {
            return null;
        }

        var collegeAccounts = database.Query<User>().AsNoTracking()
            .Where(account => account.NormalizedEmail == normalizedEmail && account.IsActive)
            .Select(account => new { account.Id, account.DisplayName, account.Email, account.PasswordHash, IsSuperAdmin = false });
        var superAdmins = database.Query<SuperAdminAccount>().AsNoTracking()
            .Where(account => account.NormalizedEmail == normalizedEmail && account.IsActive)
            .Select(account => new { account.Id, account.DisplayName, account.Email, PasswordHash = (string?)account.PasswordHash, IsSuperAdmin = true });
        var accounts = await collegeAccounts.Concat(superAdmins).Take(2).ToArrayAsync(cancellationToken);
        var account = accounts.Length == 1 ? accounts[0] : null;
        var hash = account?.PasswordHash;
        var matches = passwords.Verify(hash ?? _dummyHash, password);
        return account is not null && hash is not null && matches
            ? new(account.Id, account.DisplayName, account.Email, hash, account.IsSuperAdmin)
            : null;
    }

    internal static async Task<bool> EmailExistsAsync(IWorkflowStore database, string normalized, CancellationToken cancellationToken) =>
        await database.Query<SuperAdminAccount>().AnyAsync(account => account.NormalizedEmail == normalized, cancellationToken) ||
        await database.Query<User>().AnyAsync(
            account => account.NormalizedEmail == normalized || account.Email.ToUpper() == normalized, cancellationToken);

    internal sealed record PasswordAccount(Guid Id, string DisplayName, string Email, string? PasswordHash, bool IsSuperAdmin);
}
