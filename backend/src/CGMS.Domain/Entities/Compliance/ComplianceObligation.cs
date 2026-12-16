namespace CGMS.Domain.Entities;

public class ComplianceObligation
{
    public Guid Id { get; set; }
    public Guid DepartmentId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public string? SourceReference { get; set; }
}
