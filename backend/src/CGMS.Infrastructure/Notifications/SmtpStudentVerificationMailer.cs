using System.Net.Mail;
using CGMS.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CGMS.Infrastructure.Notifications;

internal sealed class SmtpStudentVerificationMailer(IOptions<StaffInvitationEmailOptions> options,
    ILogger<SmtpStudentVerificationMailer> logger) : IStudentVerificationMailer
{
    public bool IsEnabled => options.Value.Enabled;

    public async Task SendCodeAsync(string email, string code, CancellationToken cancellationToken)
    {
        var config = options.Value;
        using var message = new MailMessage(config.Sender, email, "Your CGMS student verification code",
            $"Your CGMS verification code is {code}.\n\nIt expires in 10 minutes and can be used once.");
        try
        {
            await SmtpEmail.SendAsync(config, message, cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && error is SmtpException or OperationCanceledException)
        {
            logger.LogWarning("Student verification email delivery failed ({ErrorType}).", error.GetType().Name);
        }
    }
}
