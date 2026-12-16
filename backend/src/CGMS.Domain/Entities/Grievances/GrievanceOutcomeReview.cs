namespace CGMS.Domain.Entities;

public class GrievanceOutcomeReview
{
    public Guid Id { get; set; }
    public Guid ProposalId { get; set; }
    public Guid ReviewerId { get; set; }
    public bool Approved { get; set; }
    public string? Feedback { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}
