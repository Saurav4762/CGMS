using CGMS.Application;
using CGMS.Infrastructure;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace CGMS.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    public string ConnectionString { get; private set; } = "";
    private ServiceProvider? services;

    public async Task InitializeAsync()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CGMS_TEST_POSTGRES") ??
            throw new InvalidOperationException("Set CGMS_TEST_POSTGRES to a local PostgreSQL connection to the postgres database."));
        if (connection.Host is not ("localhost" or "127.0.0.1" or "::1") || connection.Database != "postgres")
            throw new InvalidOperationException("Tests require a local PostgreSQL connection to the postgres database.");
        connection.Database = $"cgms_tests_{Guid.NewGuid():N}";

        ConnectionString = connection.ConnectionString;
        var configuration = new ConfigurationBuilder().Build();
        var provider = new ServiceCollection().AddLogging().AddApplication()
            .AddInfrastructure(connection.ConnectionString)
            .AddDeadlineEmail(configuration.GetSection("DeadlineEmail")).BuildServiceProvider();
        services = provider;
        await using var scope = NewScope();
        await scope.ServiceProvider.GetRequiredService<CgmsDbContext>().Database.MigrateAsync();
    }

    public AsyncServiceScope NewScope() => services!.CreateAsyncScope();

    public async Task DisposeAsync()
    {
        if (services is null) return;
        try
        {
            await using var scope = NewScope();
            foreach (var organization in await scope.ServiceProvider.GetRequiredService<OrganizationRegistry>()
                .ListAsync(CancellationToken.None))
            {
                var tenant = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = organization.DatabaseName };
                var options = new DbContextOptionsBuilder<CgmsDbContext>().UseNpgsql(tenant.ConnectionString).Options;
                await using var database = new CgmsDbContext(options);
                await database.Database.EnsureDeletedAsync();
            }
            await scope.ServiceProvider.GetRequiredService<CgmsDbContext>().Database.EnsureDeletedAsync();
        }
        finally
        {
            await services.DisposeAsync();
        }
    }
}
