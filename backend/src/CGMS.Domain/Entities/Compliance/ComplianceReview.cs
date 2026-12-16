namespace CGMS.Domain.Entities;

public class ComplianceReview
{
    public Guid Id { get; set; }
    public Guid EvidenceId { get; set; }
    public Guid ReviewerId { get; set; }
    public ComplianceReviewDecision Decision { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}

public enum ComplianceReviewDecision
{
    Approved,
    ChangesRequested
}
