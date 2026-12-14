namespace CGMS.Domain.Entities;

public class GrievanceAssignment
{
    public Guid Id { get; set; }
    public Guid GrievanceId { get; set; }
    public Guid AssigneeId { get; set; }
    public Guid AssignedById { get; set; }
    public required GrievanceAssignmentKind Kind { get; set; }
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
}

public enum GrievanceAssignmentKind
{
    CaseOfficer,
    Reviewer
}
