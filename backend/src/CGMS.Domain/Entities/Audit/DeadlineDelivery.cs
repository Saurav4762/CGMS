namespace CGMS.Domain.Entities;

public sealed class DeadlineDelivery
{
    public DeadlineNotificationKind Kind { get; set; }
    public Guid RecordId { get; set; }
    public DateOnly Occurrence { get; set; }
    public required string Reference { get; set; }
    public Guid AttemptId { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset LastAttemptAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
}

public enum DeadlineNotificationKind
{
    ComplianceReminder,
    ComplianceOverdue,
    GrievanceAcknowledgmentOverdue,
    GrievanceResolutionOverdue
}
