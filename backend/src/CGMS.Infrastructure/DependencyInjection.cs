using CGMS.Application.Common.Interfaces;
using CGMS.Application.Features.Compliance;
using CGMS.Application.Features.Deadlines;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Identity;
using CGMS.Infrastructure.Notifications;
using CGMS.Infrastructure.Persistence;
using CGMS.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CGMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddScoped<OrganizationScope>();
        services.AddSingleton(new OrganizationRegistry(connectionString));
        services.AddDbContext<CgmsDbContext>((provider, options) => options.UseNpgsql(OrganizationRegistry
            .ConnectionFor(connectionString, provider.GetRequiredService<OrganizationScope>().DatabaseName)));
        services.AddScoped<IWorkflowStore, EfWorkflowStore>();
        services.AddScoped<IComplianceReviewRepository, ComplianceReviewRepository>();
        services.AddScoped<IGrievanceIntakeRepository, GrievanceIntakeRepository>();
        services.AddScoped<IGrievanceReviewRepository, GrievanceReviewRepository>();
        services.AddScoped<IGrievanceClosureRepository, GrievanceClosureRepository>();
        services.AddScoped<IWorkflowDeadlineRepository, WorkflowDeadlineRepository>();
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        return services;
    }

    public static IServiceCollection AddDeadlineEmail(this IServiceCollection services, IConfiguration section)
    {
        services.AddOptions<DeadlineEmailOptions>().Bind(section)
            .Validate(options => options.IsValid(), "Configure a valid deadline email relay, sender, and polling interval.")
            .ValidateOnStart();
        services.AddSingleton<IDeadlineMailSender, SmtpDeadlineMailSender>();
        return services;
    }

    public static IServiceCollection AddStaffInvitationEmail(this IServiceCollection services, IConfiguration section)
    {
        services.AddOptions<StaffInvitationEmailOptions>().Bind(section)
            .Validate(options => options.IsValid(), "Configure a valid staff invitation relay, sender, and public origin.")
            .ValidateOnStart();
        services.AddScoped<IStaffInvitationMailer, SmtpStaffInvitationMailer>();
        services.AddSingleton<IStudentVerificationMailer, SmtpStudentVerificationMailer>();
        return services;
    }
}
