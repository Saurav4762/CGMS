namespace CGMS.Domain.Entities;

public class GrievanceCategory
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string NormalizedName { get; set; }
    public Guid? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;

    public static string NormalizeName(string name) => name.Trim().ToUpperInvariant();
}
