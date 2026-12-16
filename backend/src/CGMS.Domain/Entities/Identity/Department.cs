namespace CGMS.Domain.Entities;

public class Department
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public string? EscalationContactName { get; set; }
    public string? EscalationContactEmail { get; set; }
}
