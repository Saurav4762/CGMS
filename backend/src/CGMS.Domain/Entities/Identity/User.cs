namespace CGMS.Domain.Entities;

public class User
{
    public Guid Id { get; set; }
    public Guid? DepartmentId { get; set; }
    public required string Email { get; set; }
    public string? NormalizedEmail { get; set; }
    public required string DisplayName { get; set; }
    public string? PasswordHash { get; set; }
    public string? UniversityIssuer { get; set; }
    public string? UniversitySubject { get; set; }
    public bool IsActive { get; set; } = true;
}
