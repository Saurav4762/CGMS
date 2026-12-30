namespace CGMS.Infrastructure.Persistence;

public sealed class OrganizationScope
{
    public string? Slug { get; private set; }
    public string? Name { get; private set; }
    public string? DatabaseName { get; private set; }

    public void Set(string slug, string name, string databaseName)
    {
        if (Slug is not null) throw new InvalidOperationException("The organization for this scope is already set.");
        Slug = slug;
        Name = name;
        DatabaseName = databaseName;
    }
}
