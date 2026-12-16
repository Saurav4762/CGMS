namespace CGMS.Infrastructure.Notifications;

public sealed class DeadlineEmailOptions
{
    public bool Enabled { get; init; }
    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    public string Sender { get; init; } = "";
    public bool StartTls { get; init; } = true;
    public string? Username { get; init; }
    public string? Password { get; init; }
    public int PollSeconds { get; init; } = 60;

    public bool IsValid() => PollSeconds is >= 1 and <= 3600 && (!Enabled ||
        (!string.IsNullOrWhiteSpace(Host) && Port is >= 1 and <= 65_535 &&
         System.Net.Mail.MailAddress.TryCreate(Sender, out _) &&
         (StartTls || Host == "localhost" || (System.Net.IPAddress.TryParse(Host, out var ip) && System.Net.IPAddress.IsLoopback(ip))) &&
         string.IsNullOrWhiteSpace(Username) == string.IsNullOrWhiteSpace(Password)));
}
