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

    private static readonly User DummyUser = new() { Email = "", DisplayName = "" };
    private readonly string _dummyHash = passwords.Hash(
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

    public async Task<User?> VerifyAsync(IWorkflowStore database, string? email, string? password,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail is null || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
        {
            return null;
        }

        var user = await database.Query<User>().AsNoTracking().SingleOrDefaultAsync(
            account => account.NormalizedEmail == normalizedEmail && account.IsActive, cancellationToken);
        var hash = user?.PasswordHash;
        var matches = passwords.Verify(user ?? DummyUser, hash ?? _dummyHash, password);
        return hash is not null && matches ? user : null;
    }
}
