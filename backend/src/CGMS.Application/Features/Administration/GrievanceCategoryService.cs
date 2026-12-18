using System.Text.Json.Serialization;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class GrievanceCategoryService(IWorkflowStore database)
{
    public async Task<WorkflowResult> ListAsync(CancellationToken cancellationToken) =>
        Success(await database.Query<GrievanceCategory>().AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new CategoryDetails(item.Id, item.Name, item.IsActive, item.DepartmentId)).ToArrayAsync(cancellationToken));

    public async Task<WorkflowResult> CreateAsync(CreateRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (!IsValidName(name)) return Invalid("Enter a category name of 1 to 100 characters.");

        var category = new GrievanceCategory { Name = name!, NormalizedName = GrievanceCategory.NormalizeName(name!) };
        category.DepartmentId = request.DepartmentId;
        database.Add(category);
        return await SaveAsync(category, creating: true, cancellationToken);
    }

    public async Task<WorkflowResult> UpdateAsync(Guid id, UpdateRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (!IsValidName(name)) return Invalid("Enter a category name of 1 to 100 characters.");

        var category = await database.Query<GrievanceCategory>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (category is null) return Missing("That grievance category no longer exists.");

        category.Name = name!;
        category.NormalizedName = GrievanceCategory.NormalizeName(name!);
        category.IsActive = request.IsActive;
        if (request.DepartmentId.HasValue || request.ClearDepartment) category.DepartmentId = request.DepartmentId;
        return await SaveAsync(category, creating: false, cancellationToken);
    }

    private async Task<WorkflowResult> SaveAsync(GrievanceCategory category, bool creating, CancellationToken cancellationToken)
    {
        if (category.DepartmentId is Guid id &&
            !await database.Query<Department>().AnyAsync(item => item.Id == id, cancellationToken))
            return Invalid("Choose an existing department.");
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException exception) when (exception is
            { Error: PersistenceError.Duplicate, Constraint: PersistenceConstraint.GrievanceCategoryName })
        {
            return Conflict("A grievance category with that name already exists. You can reactivate it if it is archived.");
        }
        catch (PersistenceException exception) when (exception.Error is PersistenceError.ConcurrentWrite or PersistenceError.MissingReference)
        {
            return Conflict("This category changed. Refresh the list and try again.");
        }

        var details = new CategoryDetails(category.Id, category.Name, category.IsActive, category.DepartmentId);
        return creating ? Created(details) : Success(details);
    }

    private static bool IsValidName(string? name) => name is { Length: > 0 and <= 100 } && !name.Contains('\0');

    public sealed record CreateRequest(string? Name, Guid? DepartmentId = null);
    public sealed record UpdateRequest(string? Name, [property: JsonRequired] bool IsActive,
        Guid? DepartmentId = null, bool ClearDepartment = false);
    private sealed record CategoryDetails(Guid Id, string Name, bool IsActive, Guid? DepartmentId);
}
