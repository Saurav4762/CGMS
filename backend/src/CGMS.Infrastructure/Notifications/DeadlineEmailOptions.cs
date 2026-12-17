namespace CGMS.Infrastructure.Notifications;

public sealed class DeadlineEmailOptions : SmtpEmailOptions
{
    public int PollSeconds { get; init; } = 60;

    public bool IsValid() => PollSeconds is >= 1 and <= 3600 && (!Enabled || HasValidRelay());
}
