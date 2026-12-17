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

    public Task<WorkflowResult> AddAsync(CreateRequest request, CancellationToken cancellationToken) =>
        SaveAsync([request], false, cancellationToken);

    public Task<WorkflowResult> ImportAsync(CreateRequest[] rows, CancellationToken cancellationToken) =>
        SaveAsync(rows, true, cancellationToken);

    private async Task<WorkflowResult> SaveAsync(CreateRequest[] rows, bool importing, CancellationToken cancellationToken)
    {
        if (rows.Length is < 1 or > 9000) return Invalid("Provide 1 to 9,000 students.");
        var departments = await database.Query<Department>().AsNoTracking()
            .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var students = new List<StudentRosterEntry>();
        var emails = new HashSet<string>();
        foreach (var row in rows)
        {
            var email = row?.Email?.Trim();
            var normalized = AccountLogin.NormalizeEmail(email);
            var name = row?.DisplayName?.Trim();
            var prefix = importing ? $"Student {students.Count + 1}: " : "";
            if (row is null || normalized is null || email is null || string.IsNullOrEmpty(name) ||
                name.Length > 200 || name.Contains('\0'))
                return Invalid(prefix + "Enter a valid student email and a name of 1 to 200 characters.");
            if (!departments.ContainsKey(row.DepartmentId)) return Invalid(prefix + "Choose a valid department.");
            if (!emails.Add(normalized)) return Invalid(prefix + "Duplicate email in the workbook.");
            students.Add(new StudentRosterEntry
            {
                DisplayName = name, Email = email, NormalizedEmail = normalized, DepartmentId = row.DepartmentId
            });
        }

        for (var attempt = 0; attempt < 4; attempt++)
        {
            var existing = await database.Query<StudentRosterEntry>().AsNoTracking()
                .Select(item => new { item.StudentNumber, item.NormalizedEmail }).ToArrayAsync(cancellationToken);
            var registered = existing.Select(item => item.NormalizedEmail).ToHashSet();
            var duplicate = students.FirstOrDefault(item => registered.Contains(item.NormalizedEmail));
            if (duplicate is not null) return Conflict($"{duplicate.Email} already has a student roster entry.");
            var available = Enumerable.Range(1000, 9000).Except(existing.Select(item => item.StudentNumber)).ToArray();
            if (students.Count > available.Length) return Conflict($"Only {available.Length} four-digit IDs are available.");
            RandomNumberGenerator.Shuffle(available.AsSpan());
            for (var index = 0; index < students.Count; index++)
            {
                students[index].StudentNumber = available[index];
                if (attempt == 0) database.Add(students[index]);
            }
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                if (importing) return Success(new { Count = students.Count });
                var entity = students[0];
                return Created(new { entity.StudentNumber, entity.DisplayName, entity.Email, entity.DepartmentId,
                    DepartmentName = departments[entity.DepartmentId] }, entity.StudentNumber.ToString());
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
