namespace CGMS.Domain.Entities;

public class GrievanceOutcomePublication
{
    public Guid GrievanceId { get; set; }
    public Guid ReviewId { get; set; }
    public Guid SharedById { get; set; }
    public required string Message { get; set; }
    public DateTimeOffset SharedAt { get; set; }
    public Guid? ClosedById { get; set; }
}
