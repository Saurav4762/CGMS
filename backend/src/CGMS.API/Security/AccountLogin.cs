using System.Net.Mail;
using System.Security.Cryptography;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Security;

internal sealed class AccountLogin(IPasswordHasher<User> passwords)
{
    public const int MaxEmailLength = 254;
    public const int MinPasswordLength = 12;
    public const int MaxPasswordLength = 1024;

    private static readonly User DummyUser = new() { Email = "", DisplayName = "" };
    private readonly string _dummyHash = passwords.HashPassword(
        DummyUser, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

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

    public async Task<User?> VerifyAsync(CgmsDbContext database, string? email, string? password,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail is null || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
        {
            return null;
        }

        var user = await database.Users.AsNoTracking().SingleOrDefaultAsync(
            account => account.NormalizedEmail == normalizedEmail && account.IsActive, cancellationToken);
        var hash = user?.PasswordHash;
        var result = passwords.VerifyHashedPassword(user ?? DummyUser, hash ?? _dummyHash, password);
        return hash is not null && result != PasswordVerificationResult.Failed ? user : null;
    }
}
