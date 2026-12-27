namespace CGMS.Domain.Entities;

public sealed class StudentRosterEntry
{
    public Guid Id { get; set; }
    public const int StudentNumberMaxLength = 64;
    public required string StudentNumber { get; set; }

    public static string? NormalizeStudentNumber(string? input)
    {
        var number = input?.Trim();
        return number is { Length: > 0 and <= StudentNumberMaxLength } && !number.Any(char.IsControl) ? number : null;
    }
    public Guid DepartmentId { get; set; }
    public string? Faculty { get; set; }
    public required string DisplayName { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    public DateTimeOffset? CodeRequestedAt { get; set; }
    public string? CodeHash { get; set; }
    public int FailedAttempts { get; set; }
    public bool Archived { get; set; }
    public DateTimeOffset? SessionLastSeenAt { get; set; }
    public Guid? SessionId { get; set; }
    public Guid VerificationVersion { get; set; } = Guid.NewGuid();
}
