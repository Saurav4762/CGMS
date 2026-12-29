using CGMS.Application.Features.Deadlines;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Infrastructure.Persistence.Repositories;

internal sealed class WorkflowDeadlineRepository(CgmsDbContext database) : IWorkflowDeadlineRepository
{
    private const int BatchSize = 25;
    private static readonly DateOnly GrievanceOccurrence = new(2000, 1, 1);

    public Task<WorkflowDeadlinePolicy> GetPolicyAsync(CancellationToken cancellationToken) =>
        database.WorkflowDeadlinePolicies.AsNoTracking().SingleAsync(cancellationToken);

    public Task SavePolicyAsync(WorkflowDeadlinePolicy policy, CancellationToken cancellationToken) =>
        database.WorkflowDeadlinePolicies.Where(item => item.Id == WorkflowDeadlinePolicy.DefaultId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ComplianceReminderDays, policy.ComplianceReminderDays)
                .SetProperty(item => item.AcknowledgmentHours, policy.AcknowledgmentHours)
                .SetProperty(item => item.ResolutionHours, policy.ResolutionHours)
                .SetProperty(item => item.TimeZoneId, policy.TimeZoneId), cancellationToken);

    public Task<DeadlineDelivery[]> GetRecentDeliveriesAsync(CancellationToken cancellationToken) =>
        database.DeadlineDeliveries.AsNoTracking().OrderByDescending(item => item.LastAttemptAt).ThenBy(item => item.RecordId)
            .Take(BatchSize).ToArrayAsync(cancellationToken);

    public async Task<DeadlineNotification[]> GetDueNotificationsAsync(WorkflowDeadlinePolicy policy, DateOnly today,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var upcoming = await ComplianceNotifications(DeadlineNotificationKind.ComplianceReminder, today,
            today.AddDays(policy.ComplianceReminderDays), now).Take(BatchSize).ToArrayAsync(cancellationToken);
        var overdue = await ComplianceNotifications(DeadlineNotificationKind.ComplianceOverdue, today, today, now)
            .Take(BatchSize).ToArrayAsync(cancellationToken);
        var acknowledgments = await GrievanceNotifications(DeadlineNotificationKind.GrievanceAcknowledgmentOverdue,
            now.AddHours(-policy.AcknowledgmentHours), now).Take(BatchSize).ToArrayAsync(cancellationToken);
        var resolutions = await GrievanceNotifications(DeadlineNotificationKind.GrievanceResolutionOverdue,
            now.AddHours(-policy.ResolutionHours), now).Take(BatchSize).ToArrayAsync(cancellationToken);
        return [.. upcoming, .. overdue, .. acknowledgments, .. resolutions];
    }

    public Task<DeadlineNotification?> RefreshDueNotificationAsync(DeadlineNotification candidate, WorkflowDeadlinePolicy policy,
        DateOnly today, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var query = candidate.Kind switch
        {
            DeadlineNotificationKind.ComplianceReminder or DeadlineNotificationKind.ComplianceOverdue =>
                ComplianceNotifications(candidate.Kind, today, today.AddDays(policy.ComplianceReminderDays), now,
                    candidate.RecordId, candidate.Occurrence),
            DeadlineNotificationKind.GrievanceAcknowledgmentOverdue =>
                GrievanceNotifications(candidate.Kind, now.AddHours(-policy.AcknowledgmentHours), now, candidate.RecordId),
            _ => GrievanceNotifications(candidate.Kind, now.AddHours(-policy.ResolutionHours), now, candidate.RecordId)
        };
        return query.SingleOrDefaultAsync(cancellationToken);
    }

    private IQueryable<DeadlineNotification> ComplianceNotifications(DeadlineNotificationKind kind, DateOnly today,
        DateOnly cutoff, DateTimeOffset now, Guid? recordId = null, DateOnly? occurrence = null)
    {
        var overdue = kind == DeadlineNotificationKind.ComplianceOverdue;
        return from task in database.ComplianceTasks.AsNoTracking()
               join obligation in database.ComplianceObligations on task.ObligationId equals obligation.Id
               join department in database.Departments on obligation.DepartmentId equals department.Id
               join owner in database.Users on task.OwnerId equals owner.Id
               where (!recordId.HasValue || task.Id == recordId) && (!occurrence.HasValue || task.DueDate == occurrence) &&
                   (task.Status == ComplianceTaskStatus.Assigned || task.Status == ComplianceTaskStatus.InProgress ||
                   task.Status == ComplianceTaskStatus.ChangesRequested) &&
                   (overdue ? task.DueDate < today && department.EscalationContactEmail != null :
                       task.DueDate >= today && task.DueDate <= cutoff && owner.IsActive && owner.PasswordHash != null) &&
                   !database.DeadlineDeliveries.Any(item => item.Kind == kind && item.RecordId == task.Id &&
                       item.Occurrence == task.DueDate && (item.SentAt != null || item.NextAttemptAt > now))
               orderby task.DueDate, task.Id
               select new DeadlineNotification(kind, task.Id, task.DueDate, task.Id.ToString(),
                   overdue ? department.EscalationContactEmail! : owner.Email);
    }

    private IQueryable<DeadlineNotification> GrievanceNotifications(DeadlineNotificationKind kind, DateTimeOffset cutoff,
        DateTimeOffset now, Guid? recordId = null)
    {
        var acknowledgment = kind == DeadlineNotificationKind.GrievanceAcknowledgmentOverdue;
        return from grievance in database.Grievances.AsNoTracking()
               join department in database.Departments on grievance.DepartmentId equals department.Id
               where (!recordId.HasValue || grievance.Id == recordId) &&
                   grievance.SubmittedAt <= cutoff && department.EscalationContactEmail != null &&
                   (acknowledgment ? grievance.Status == GrievanceStatus.Submitted :
                       grievance.Status != GrievanceStatus.Resolved && grievance.Status != GrievanceStatus.Closed &&
                       grievance.Status != GrievanceStatus.Cancelled) &&
                   !database.DeadlineDeliveries.Any(item => item.Kind == kind && item.RecordId == grievance.Id &&
                       item.Occurrence == GrievanceOccurrence && (item.SentAt != null || item.NextAttemptAt > now))
               orderby grievance.SubmittedAt, grievance.Id
               select new DeadlineNotification(kind, grievance.Id, GrievanceOccurrence, grievance.Reference,
                   department.EscalationContactEmail!);
    }

    public async Task<bool> TryClaimAsync(DeadlineNotification notice, Guid attempt, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var leaseUntil = now.AddMinutes(5);
        var updated = await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DeadlineDeliveries" ("Kind", "RecordId", "Occurrence", "Reference", "AttemptId",
                "Attempts", "LastAttemptAt", "NextAttemptAt")
            VALUES ({notice.Kind.ToString()}, {notice.RecordId}, {notice.Occurrence}, {notice.Reference}, {attempt}, 1, {now}, {leaseUntil})
            ON CONFLICT ("Kind", "RecordId", "Occurrence") DO UPDATE SET
                "AttemptId" = EXCLUDED."AttemptId", "Attempts" = "DeadlineDeliveries"."Attempts" + 1,
                "LastAttemptAt" = EXCLUDED."LastAttemptAt", "NextAttemptAt" = EXCLUDED."NextAttemptAt"
            WHERE "DeadlineDeliveries"."SentAt" IS NULL AND "DeadlineDeliveries"."NextAttemptAt" <= {now}
            """, cancellationToken);
        return updated == 1;
    }

    public Task FinishAttemptAsync(DeadlineNotification notice, Guid attempt, DateTimeOffset now, bool delivered,
        CancellationToken cancellationToken) => database.DeadlineDeliveries
        .Where(item => item.Kind == notice.Kind && item.RecordId == notice.RecordId && item.Occurrence == notice.Occurrence &&
            item.AttemptId == attempt && item.SentAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.SentAt, delivered ? now : (DateTimeOffset?)null)
            .SetProperty(item => item.NextAttemptAt, now.AddMinutes(15)), cancellationToken);
}
