namespace CGMS.Application.Common.Interfaces;

public interface IStudentVerificationMailer
{
    bool IsEnabled { get; }
    Task SendCodeAsync(string email, string code, CancellationToken cancellationToken);
}
