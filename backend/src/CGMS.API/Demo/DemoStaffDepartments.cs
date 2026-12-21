using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Demo;

internal static class DemoStaffDepartments
{
    private static readonly string[] CollegeDepartments =
    [
        "Academic Affairs", "Accounts and Finance", "Admissions", "Alumni Relations", "Business and Management",
        "Campus Security", "Career Services and Placement", "Education", "Examinations", "Facilities and Maintenance",
        "Health and Counseling", "Human Resources", "Humanities and Social Sciences", "Information Technology",
        "Library", "Procurement and Stores", "Quality Assurance", "Registrar", "Research and Development",
        "Science and Technology", "Sports and Activities", "Student Affairs"
    ];

    internal static async Task ConfigureAsync(CgmsDbContext db, CancellationToken token)
    {
        var departments = await db.Departments.ToListAsync(token);
        var existingNames = departments.Select(department => department.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in CollegeDepartments.Where(name => !existingNames.Contains(name)))
        {
            var department = new Department { Id = Guid.NewGuid(), Name = name };
            db.Departments.Add(department);
            departments.Add(department);
        }

        var sharedAccounts = DemoWorkspace.Accounts.Where(account => account.ShareForDemo).ToDictionary(account => account.Email);
        var emails = sharedAccounts.Keys.ToArray();
        var users = await db.Users.Where(user => emails.Contains(user.Email)).ToListAsync(token);
        var roles = await db.Roles.ToDictionaryAsync(role => role.Name, token);
        foreach (var user in users)
        {
            var roleId = roles[sharedAccounts[user.Email].Role].Id;
            var grants = await db.UserRoles.Where(grant => grant.UserId == user.Id && grant.RoleId == roleId).ToListAsync(token);
            db.UserRoles.RemoveRange(grants.Where(grant => grant.DepartmentId == null));
            var covered = grants.Where(grant => grant.DepartmentId.HasValue).Select(grant => grant.DepartmentId!.Value).ToHashSet();
            foreach (var department in departments.Where(department => !covered.Contains(department.Id)))
                db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId, DepartmentId = department.Id });
        }
    }
}
