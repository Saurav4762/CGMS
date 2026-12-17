namespace CGMS.Domain.Entities;

public sealed class StudentRosterEntry
{
    public Guid Id { get; set; }
    public int StudentNumber { get; set; }
    public Guid DepartmentId { get; set; }
    public required string DisplayName { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public DateTimeOffset? CodeRequestedAt { get; set; }
    public string? CodeHash { get; set; }
    public int FailedAttempts { get; set; }
    public Guid VerificationVersion { get; set; } = Guid.NewGuid();
}
