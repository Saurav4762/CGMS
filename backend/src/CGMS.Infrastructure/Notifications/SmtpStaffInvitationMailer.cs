using System.Net.Mail;
using CGMS.Application.Common.Interfaces;
using CGMS.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CGMS.Infrastructure.Notifications;

internal sealed class SmtpStaffInvitationMailer(IOptions<StaffInvitationEmailOptions> options, OrganizationScope organization,
    ILogger<SmtpStaffInvitationMailer> logger) : IStaffInvitationMailer
{
    public bool IsEnabled => options.Value.Enabled;

    public async Task<bool> SendAsync(string email, string token, CancellationToken cancellationToken)
    {
        var config = options.Value;
        var link = new UriBuilder(config.PublicOrigin) { Fragment = "staff-invite=" + token }.Uri;
        if (organization.Slug is { } slug)
            link = new UriBuilder(link) { Path = $"/org/{slug}/" }.Uri;
        using var message = new MailMessage(config.Sender, email, "Your CGMS staff invitation",
            $"Open this link to set your name and password:\n\n{link}\n\nThis link expires after 24 hours and can be used once.");

        try
        {
            await SmtpEmail.SendAsync(config, message, cancellationToken);
            return true;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && error is SmtpException or OperationCanceledException)
        {
            logger.LogWarning("Staff invitation email delivery failed ({ErrorType}).", error.GetType().Name);
            return false;
        }
    }
}
