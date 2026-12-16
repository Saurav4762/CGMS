namespace CGMS.Application.Common.Models;

public sealed record RoleScope(Guid UserId, string DisplayName, bool OrganizationWide, Guid[] DepartmentIds)
{
    public bool Includes(Guid departmentId) => OrganizationWide || DepartmentIds.Contains(departmentId);
}
