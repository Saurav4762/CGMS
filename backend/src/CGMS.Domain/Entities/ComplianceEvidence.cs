namespace CGMS.Domain.Entities;

public class ComplianceEvidence
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid SubmittedById { get; set; }
    public required string FileName { get; set; }
    public required byte[] Content { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
}
