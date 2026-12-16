using CGMS.Application.Features.Deadlines;
using CGMS.Infrastructure.Notifications;
using Microsoft.Extensions.Options;

namespace CGMS.API;

internal sealed class DeadlineNotificationWorker(IServiceScopeFactory scopes, IOptions<DeadlineEmailOptions> options,
    ILogger<DeadlineNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<DeadlineNotificationProcessor>().RunAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "The deadline notification check failed. It will run again on the next interval.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
