using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using Microsoft.AspNetCore.Identity;

namespace CGMS.Infrastructure.Identity;

internal sealed class PasswordHashService(IPasswordHasher<User> hasher) : IPasswordHashService
{
    public string Hash(User user, string password) => hasher.HashPassword(user, password);

    public bool Verify(User user, string hash, string password) =>
        hasher.VerifyHashedPassword(user, hash, password) != PasswordVerificationResult.Failed;
}
