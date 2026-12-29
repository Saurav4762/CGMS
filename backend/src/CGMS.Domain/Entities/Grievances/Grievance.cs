namespace CGMS.Domain.Entities;

public class Grievance
{
    public Guid Id { get; set; }
    public Guid? FilerId { get; set; }
    public Guid? StudentRosterEntryId { get; set; }
    public Guid? DepartmentId { get; set; }
    public required string Reference { get; set; }
    public required string Subject { get; set; }
    public required string Description { get; set; }
    public string? Category { get; set; }
    public DateTimeOffset SubmittedAt { get; set; } = DateTimeOffset.UtcNow;
    public GrievanceStatus Status { get; set; } = GrievanceStatus.Submitted;
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ClosureReason { get; set; }
}

public enum GrievanceStatus
{
    Submitted,
    Acknowledged,
    Assigned,
    Investigating,
    AwaitingReview,
    Resolved,
    Closed,
    Cancelled
}
