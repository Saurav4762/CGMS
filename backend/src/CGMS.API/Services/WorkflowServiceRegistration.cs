namespace CGMS.API.Services;

internal static class WorkflowServiceRegistration
{
    public static IServiceCollection AddWorkflowServices(this IServiceCollection services) => services
        .AddScoped<AccountAuthenticationService>()
        .AddScoped<AdministrationService>()
        .AddScoped<ComplianceObligationService>()
        .AddScoped<ComplianceTaskService>()
        .AddScoped<ComplianceReviewService>()
        .AddScoped<GrievanceSubmissionService>()
        .AddScoped<GrievanceIntakeService>()
        .AddScoped<GrievanceCaseService>()
        .AddScoped<GrievanceReviewService>()
        .AddScoped<GrievanceClosureService>()
        .AddScoped<ReportingService>()
        .AddScoped<WorkflowAuditService>();
}
