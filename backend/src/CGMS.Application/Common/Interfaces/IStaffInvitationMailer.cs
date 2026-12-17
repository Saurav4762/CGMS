namespace CGMS.Application.Common.Interfaces;

public interface IStaffInvitationMailer
{
    bool IsEnabled { get; }
    Task<bool> SendAsync(string email, string token, CancellationToken cancellationToken);
}
