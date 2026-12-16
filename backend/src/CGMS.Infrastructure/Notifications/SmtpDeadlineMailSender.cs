using System.Globalization;
using System.Net;
using System.Net.Mail;
using CGMS.Application.Features.Deadlines;
using CGMS.Domain.Entities;
using Microsoft.Extensions.Options;

namespace CGMS.Infrastructure.Notifications;

internal sealed class SmtpDeadlineMailSender(IOptions<DeadlineEmailOptions> options) : IDeadlineMailSender
{
    public bool IsEnabled => options.Value.Enabled;

    public async Task SendAsync(DeadlineNotification notice, CancellationToken cancellationToken)
    {
        var config = options.Value;
        var subject = notice.Kind switch
        {
            DeadlineNotificationKind.ComplianceReminder => "CGMS compliance deadline approaching",
            DeadlineNotificationKind.ComplianceOverdue => "CGMS compliance deadline missed",
            DeadlineNotificationKind.GrievanceAcknowledgmentOverdue => "CGMS grievance acknowledgment target missed",
            DeadlineNotificationKind.GrievanceResolutionOverdue => "CGMS grievance resolution target missed",
            _ => throw new ArgumentOutOfRangeException(nameof(notice))
        };
        var compliance = notice.Kind is DeadlineNotificationKind.ComplianceReminder or DeadlineNotificationKind.ComplianceOverdue;
        var record = compliance
            ? $"Task ID: {notice.Reference}\nDue date: {notice.Occurrence.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
            : $"Case reference: {notice.Reference}";

        using var message = new MailMessage(config.Sender, notice.Recipient, subject,
            $"{record}\n\nOpen CGMS to review the item using your authorized account.");
        message.Headers.Add("Message-ID", $"<cgms-{notice.Kind}-{notice.RecordId:N}-{notice.Occurrence.DayNumber}@{message.From!.Host}>");
        using var client = new SmtpClient(config.Host, config.Port) { EnableSsl = config.StartTls, UseDefaultCredentials = false };
        if (!string.IsNullOrWhiteSpace(config.Username)) client.Credentials = new NetworkCredential(config.Username, config.Password);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await client.SendMailAsync(message, timeout.Token);
    }
}
