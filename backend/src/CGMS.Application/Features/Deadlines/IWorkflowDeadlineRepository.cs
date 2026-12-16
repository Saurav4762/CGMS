using CGMS.Domain.Entities;

namespace CGMS.Application.Features.Deadlines;

public interface IWorkflowDeadlineRepository
{
    Task<WorkflowDeadlinePolicy> GetPolicyAsync(CancellationToken cancellationToken);
    Task SavePolicyAsync(WorkflowDeadlinePolicy policy, CancellationToken cancellationToken);
    Task<DeadlineDelivery[]> GetRecentDeliveriesAsync(CancellationToken cancellationToken);
    Task<DeadlineNotification[]> GetDueNotificationsAsync(WorkflowDeadlinePolicy policy, DateOnly today,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<DeadlineNotification?> RefreshDueNotificationAsync(DeadlineNotification candidate, WorkflowDeadlinePolicy policy,
        DateOnly today, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> TryClaimAsync(DeadlineNotification notice, Guid attempt, DateTimeOffset now, CancellationToken cancellationToken);
    Task FinishAttemptAsync(DeadlineNotification notice, Guid attempt, DateTimeOffset now, bool delivered,
        CancellationToken cancellationToken);
}

public sealed record DeadlineNotification(DeadlineNotificationKind Kind, Guid RecordId, DateOnly Occurrence,
    string Reference, string Recipient);

public interface IDeadlineMailSender
{
    bool IsEnabled { get; }
    Task SendAsync(DeadlineNotification notice, CancellationToken cancellationToken);
}
