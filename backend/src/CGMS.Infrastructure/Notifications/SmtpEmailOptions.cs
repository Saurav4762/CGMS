using System.Net;
using System.Net.Mail;

namespace CGMS.Infrastructure.Notifications;

public abstract class SmtpEmailOptions
{
    public bool Enabled { get; init; }
    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    public string Sender { get; init; } = "";
    public bool StartTls { get; init; } = true;
    public string? Username { get; init; }
    public string? Password { get; init; }

    protected bool HasValidRelay() => !string.IsNullOrWhiteSpace(Host) && Port is >= 1 and <= 65_535 &&
        MailAddress.TryCreate(Sender, out _) &&
        (StartTls || Host == "localhost" || (IPAddress.TryParse(Host, out var ip) && IPAddress.IsLoopback(ip))) &&
        string.IsNullOrWhiteSpace(Username) == string.IsNullOrWhiteSpace(Password);
}

internal static class SmtpEmail
{
    public static async Task SendAsync(SmtpEmailOptions config, MailMessage message, CancellationToken cancellationToken)
    {
        using var client = new SmtpClient(config.Host, config.Port) { EnableSsl = config.StartTls, UseDefaultCredentials = false };
        if (!string.IsNullOrWhiteSpace(config.Username))
            client.Credentials = new NetworkCredential(config.Username, config.Password);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        await client.SendMailAsync(message, timeout.Token);
    }
}
