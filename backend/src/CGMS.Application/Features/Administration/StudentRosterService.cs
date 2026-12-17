using System.Security.Cryptography;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class StudentRosterService(IWorkflowStore database)
{
    public async Task<WorkflowResult> ListAsync(CancellationToken cancellationToken) =>
        Success(await (from student in database.Query<StudentRosterEntry>().AsNoTracking()
            join department in database.Query<Department>() on student.DepartmentId equals department.Id
            orderby student.StudentNumber
            select new { student.StudentNumber, student.DisplayName, student.Email, student.DepartmentId, DepartmentName = department.Name })
            .ToArrayAsync(cancellationToken));

    public async Task<WorkflowResult> AddAsync(CreateRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim();
        var normalized = AccountLogin.NormalizeEmail(email);
        var name = request.DisplayName?.Trim();
        if (normalized is null || email is null || string.IsNullOrEmpty(name) || name.Length > 200 || name.Contains('\0'))
            return Invalid("Enter a valid student email and a name of 1 to 200 characters.");

        var department = await database.Query<Department>().AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == request.DepartmentId, cancellationToken);
        if (department is null) return Invalid("Choose a valid department.");

        var entries = database.Query<StudentRosterEntry>();
        var entity = new StudentRosterEntry { DisplayName = name, Email = email, NormalizedEmail = normalized, DepartmentId = department.Id };
        database.Add(entity);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (await entries.AnyAsync(item => item.NormalizedEmail == normalized, cancellationToken))
                return Conflict("That email already has a student roster entry.");
            var assigned = await entries.Select(item => item.StudentNumber).ToArrayAsync(cancellationToken);
            var available = Enumerable.Range(1000, 9000).Except(assigned).ToArray();
            if (available.Length == 0) return Conflict("All four-digit student IDs have been assigned.");
            entity.StudentNumber = available[RandomNumberGenerator.GetInt32(available.Length)];
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                return Created(new { entity.StudentNumber, entity.DisplayName, entity.Email, entity.DepartmentId,
                    DepartmentName = department.Name }, entity.StudentNumber.ToString());
            }
            catch (PersistenceException error) when (error.Error == PersistenceError.Duplicate)
            {
                // Re-read the allocated IDs and email before retrying a competing insert.
            }
            catch (PersistenceException error) when (error.Error == PersistenceError.MissingReference)
            {
                return Conflict("The department changed. Refresh and try again.");
            }
        }
        return Retry("The roster changed while allocating a student ID. Try again.");
    }

    public sealed record CreateRequest(string? DisplayName, string? Email, Guid DepartmentId);
}
