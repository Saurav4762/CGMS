namespace CGMS.Domain.Entities;

public sealed class Organization
{
    public required string Slug { get; init; }
    public required string Name { get; init; }
    public required string DatabaseName { get; init; }
    public bool Ready { get; set; }
}
