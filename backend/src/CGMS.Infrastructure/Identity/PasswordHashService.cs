using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace CGMS.Infrastructure.Identity;

internal sealed class PasswordHashService(IPasswordHasher<User> hasher) : IPasswordHashService
{
    private static readonly User HashSubject = new() { Email = "", DisplayName = "" };

    public string Hash(string password) => hasher.HashPassword(HashSubject, password);

    public bool Verify(string hash, string password) =>
        hasher.VerifyHashedPassword(HashSubject, hash, password) != PasswordVerificationResult.Failed;
}
