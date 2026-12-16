namespace CGMS.Domain.Entities;

public class WorkflowAuditEvent
{
    public long Id { get; set; }
    public Guid ActorId { get; set; }
    public required string ActorName { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public required string Workflow { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public required string Reference { get; set; }
    public required string Changes { get; set; }
}
