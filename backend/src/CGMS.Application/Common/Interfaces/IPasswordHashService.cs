namespace CGMS.Application.Common.Interfaces;

public interface IPasswordHashService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}
