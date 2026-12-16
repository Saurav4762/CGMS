using CGMS.Domain.Entities;

namespace CGMS.Application.Common.Interfaces;

public interface IPasswordHashService
{
    string Hash(User user, string password);
    bool Verify(User user, string hash, string password);
}
