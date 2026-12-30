using CGMS.Application.Features.Deadlines;
using CGMS.Infrastructure.Notifications;
using CGMS.Infrastructure.Persistence;
using CGMS.Domain.Entities;
using Microsoft.Extensions.Options;

namespace CGMS.API;

internal sealed class DeadlineNotificationWorker(IServiceScopeFactory scopes, OrganizationRegistry registry, IOptions<DeadlineEmailOptions> options,
    ILogger<DeadlineNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        do
        {
            await CheckAsync(null, stoppingToken);
            try
            {
                foreach (var organization in await registry.ListAsync(stoppingToken))
                    if (organization.Ready) await CheckAsync(organization, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Could not list organizations for deadline notifications.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CheckAsync(Organization? organization, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (organization is not null)
                scope.ServiceProvider.GetRequiredService<OrganizationScope>()
                    .Set(organization.Slug, organization.Name, organization.DatabaseName);
            await scope.ServiceProvider.GetRequiredService<DeadlineNotificationProcessor>().RunAsync(stoppingToken);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The deadline notification check failed for {Organization}. It will retry on the next interval.",
                organization?.Slug ?? "default");
        }
    }
}
