using System.Text.Json.Serialization;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Deadlines;

public sealed class WorkflowDeadlineService(IWorkflowDeadlineRepository repository, IDeadlineMailSender mail)
{
    public async Task<GrievanceTargets> GetGrievanceTargetsAsync(DateTimeOffset submittedAt, CancellationToken cancellationToken)
    {
        var policy = await repository.GetPolicyAsync(cancellationToken);
        return new(submittedAt.AddHours(policy.AcknowledgmentHours), submittedAt.AddHours(policy.ResolutionHours));
    }

    public async Task<WorkflowResult> ReadAsync(CancellationToken cancellationToken)
    {
        var policy = await repository.GetPolicyAsync(cancellationToken);
        var deliveries = await repository.GetRecentDeliveriesAsync(cancellationToken);
        var timeZones = TimeZoneInfo.GetSystemTimeZones()
            .Select(zone => TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : zone.Id)
            .Concat(["UTC", "Asia/Kathmandu", policy.TimeZoneId])
            .Where(id => TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return Success(new { Policy = AsSettings(policy), TimeZones = timeZones, EmailEnabled = mail.IsEnabled,
            Deliveries = deliveries.Select(item => new { Kind = item.Kind.ToString(), item.Reference, item.Occurrence,
                item.Attempts, item.LastAttemptAt, item.SentAt }) });
    }

    public async Task<WorkflowResult> UpdateAsync(Settings request, CancellationToken cancellationToken)
    {
        var zone = request.TimeZoneId?.Trim();
        if (request.ComplianceReminderDays is < 0 or > 90 || request.AcknowledgmentHours is < 1 or > 8_760 ||
            request.ResolutionHours < request.AcknowledgmentHours || request.ResolutionHours > 8_760)
            return Invalid("Use 0–90 reminder days and 1–8760 target hours. Resolution must allow at least as much time as acknowledgment.");
        if (zone is not { Length: > 0 and <= 100 } || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
            return Invalid("Enter a valid time zone, such as UTC or Asia/Kathmandu.");

        var policy = new WorkflowDeadlinePolicy { ComplianceReminderDays = request.ComplianceReminderDays,
            AcknowledgmentHours = request.AcknowledgmentHours, ResolutionHours = request.ResolutionHours, TimeZoneId = zone };
        await repository.SavePolicyAsync(policy, cancellationToken);
        return Success(AsSettings(policy));
    }

    private static Settings AsSettings(WorkflowDeadlinePolicy policy) =>
        new(policy.ComplianceReminderDays, policy.AcknowledgmentHours, policy.ResolutionHours, policy.TimeZoneId);

    public sealed record Settings([property: JsonRequired] int ComplianceReminderDays, [property: JsonRequired] int AcknowledgmentHours,
        [property: JsonRequired] int ResolutionHours, string? TimeZoneId);
    public sealed record GrievanceTargets(DateTimeOffset AcknowledgmentDueAt, DateTimeOffset ResolutionDueAt);
}
