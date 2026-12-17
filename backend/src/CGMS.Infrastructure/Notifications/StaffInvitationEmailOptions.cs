namespace CGMS.Infrastructure.Notifications;

public sealed class StaffInvitationEmailOptions : SmtpEmailOptions
{
    public string PublicOrigin { get; init; } = "";

    public bool IsValid() => !Enabled || HasValidRelay() &&
        Uri.TryCreate(PublicOrigin, UriKind.Absolute, out var origin) &&
        (origin.Scheme == Uri.UriSchemeHttps || origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback) &&
        origin.AbsolutePath == "/" && origin.Query.Length == 0 && origin.Fragment.Length == 0 && origin.UserInfo.Length == 0;
}
