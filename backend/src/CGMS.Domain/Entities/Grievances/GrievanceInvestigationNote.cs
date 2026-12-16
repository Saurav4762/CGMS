namespace CGMS.Domain.Entities;

public class GrievanceInvestigationNote
{
    public Guid Id { get; set; }
    public Guid GrievanceId { get; set; }
    public Guid AuthorId { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
