namespace CGMS.Domain.Entities;

public class ComplianceTask
{
    public Guid Id { get; set; }
    public Guid ObligationId { get; set; }
    public Guid OwnerId { get; set; }
    public DateOnly DueDate { get; set; }
    public ComplianceTaskStatus Status { get; set; } = ComplianceTaskStatus.Assigned;
    public string? ProgressNote { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public enum ComplianceTaskStatus
{
    Assigned,
    InProgress,
    AwaitingReview,
    ChangesRequested,
    Completed
}
