namespace CGMS.Domain.Entities;

public class GrievanceOutcomeProposal
{
    public Guid Id { get; set; }
    public Guid GrievanceId { get; set; }
    public Guid ProposedById { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
}
