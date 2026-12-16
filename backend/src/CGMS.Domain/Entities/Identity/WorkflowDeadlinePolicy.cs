namespace CGMS.Domain.Entities;

public sealed class WorkflowDeadlinePolicy
{
    public const int DefaultId = 1;
    public int Id { get; set; } = DefaultId;
    public int ComplianceReminderDays { get; set; } = 7;
    public int AcknowledgmentHours { get; set; } = 24;
    public int ResolutionHours { get; set; } = 168;
    public string TimeZoneId { get; set; } = "UTC";
}
