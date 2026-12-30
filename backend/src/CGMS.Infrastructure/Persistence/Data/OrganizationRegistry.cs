using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.Infrastructure.Persistence;

public sealed class OrganizationRegistry(string connectionString)
{
    private CgmsDbContext Open(string? databaseName = null) => new(new DbContextOptionsBuilder<CgmsDbContext>()
        .UseNpgsql(ConnectionFor(connectionString, databaseName)).Options);

    internal static string ConnectionFor(string connectionString, string? databaseName) =>
        databaseName is null ? connectionString : new NpgsqlConnectionStringBuilder(connectionString) { Database = databaseName }.ConnectionString;

    public async Task<Organization[]> ListAsync(CancellationToken cancellationToken)
    {
        await using var database = Open();
        return await database.Organizations.AsNoTracking().OrderBy(item => item.Name).ToArrayAsync(cancellationToken);
    }

    public async Task<Organization?> FindAsync(string slug, CancellationToken cancellationToken)
    {
        await using var database = Open();
        return await database.Organizations.AsNoTracking().SingleOrDefaultAsync(item => item.Slug == slug, cancellationToken);
    }

    public async Task<Organization?> ReserveAsync(string slug, string name, CancellationToken cancellationToken)
    {
        await using var database = Open();
        var organization = await database.Organizations.FindAsync([slug], cancellationToken);
        if (organization is not null) return organization.Name == name ? organization : null;

        organization = new() { Slug = slug, Name = name, DatabaseName = $"cgms_org_{Guid.NewGuid():N}" };
        database.Organizations.Add(organization);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return organization;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var existing = await FindAsync(slug, cancellationToken);
            return existing?.Name == name ? existing : null;
        }
    }

    public async Task MigrateAsync(Organization organization, CancellationToken cancellationToken)
    {
        await using var tenantDatabase = Open(organization.DatabaseName);
        await tenantDatabase.Database.MigrateAsync(cancellationToken);
        if (organization.Ready) return;
        await using var database = Open();
        await database.Organizations.Where(item => item.Slug == organization.Slug)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Ready, true), cancellationToken);
    }
}
