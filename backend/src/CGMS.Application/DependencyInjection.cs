using CGMS.Application.Features.Administration;
using CGMS.Application.Features.Audit;
using CGMS.Application.Features.Authentication;
using CGMS.Application.Features.Compliance;
using CGMS.Application.Features.Deadlines;
using CGMS.Application.Features.Grievances;
using CGMS.Application.Features.Reporting;
using Microsoft.Extensions.DependencyInjection;

namespace CGMS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) => services
        .AddSingleton<AccountLogin>()
        .AddScoped<AccountAuthenticationService>()
        .AddScoped<UniversityProvisioningService>()
        .AddScoped<AdminBootstrapService>()
        .AddScoped<AdministrationService>()
        .AddScoped<StaffInvitationService>()
        .AddScoped<StudentRosterService>()
        .AddScoped<StudentVerificationService>()
        .AddScoped<GrievanceCategoryService>()
        .AddScoped<ComplianceObligationService>()
        .AddScoped<ComplianceTaskService>()
        .AddScoped<ComplianceReviewService>()
        .AddScoped<WorkflowDeadlineService>()
        .AddScoped<DeadlineNotificationProcessor>()
        .AddScoped<GrievanceSubmissionService>()
        .AddScoped<GrievanceIntakeService>()
        .AddScoped<GrievanceCaseService>()
        .AddScoped<GrievanceReviewService>()
        .AddScoped<GrievanceClosureService>()
        .AddScoped<ReportingService>()
        .AddScoped<WorkflowAuditService>();
}
