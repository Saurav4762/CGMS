using CGMS.Application.Common.Interfaces;
using CGMS.Application.Features.Compliance;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Identity;
using CGMS.Infrastructure.Persistence;
using CGMS.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CGMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CgmsDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IWorkflowStore, EfWorkflowStore>();
        services.AddScoped<IComplianceReviewRepository, ComplianceReviewRepository>();
        services.AddScoped<IGrievanceIntakeRepository, GrievanceIntakeRepository>();
        services.AddScoped<IGrievanceReviewRepository, GrievanceReviewRepository>();
        services.AddScoped<IGrievanceClosureRepository, GrievanceClosureRepository>();
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        return services;
    }
}
