using Microsoft.Extensions.Logging;

namespace CGMS.Application.Features.Deadlines;

public sealed class DeadlineNotificationProcessor(IWorkflowDeadlineRepository repository, IDeadlineMailSender mail,
    ILogger<DeadlineNotificationProcessor> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!mail.IsEnabled) return;

        var now = DateTimeOffset.UtcNow;
        var policy = await repository.GetPolicyAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(policy.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var notices = await repository.GetDueNotificationsAsync(policy, today, now, cancellationToken);
        foreach (var candidate in notices)
        {
            now = DateTimeOffset.UtcNow;
            today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var notice = await repository.RefreshDueNotificationAsync(candidate, policy, today, now, cancellationToken);
            if (notice is null) continue;
            var attempt = Guid.NewGuid();
            if (!await repository.TryClaimAsync(notice, attempt, now, cancellationToken)) continue;

            var delivered = false;
            try
            {
                await mail.SendAsync(notice, cancellationToken);
                delivered = true;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Deadline email {Kind} for record {RecordId} failed with {ErrorType} and will be retried if still due.",
                    notice.Kind, notice.RecordId, exception.GetType().Name);
            }

            await repository.FinishAttemptAsync(notice, attempt, DateTimeOffset.UtcNow, delivered, cancellationToken);
        }
    }
}
