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
        var studentNumbers = new HashSet<string>();
        foreach (var row in rows)
        {
            var email = row?.Email?.Trim();
            var normalized = AccountLogin.NormalizeEmail(email);
            var name = row?.DisplayName?.Trim();
            var studentNumber = StudentRosterEntry.NormalizeStudentNumber(row?.StudentNumber);
            var prefix = importing ? $"Student {students.Count + 1}: " : "";
            if (row is null || normalized is null || email is null || string.IsNullOrEmpty(name) ||
                name.Length > 200 || name.Contains('\0'))
                return Invalid(prefix + "Enter a valid student email and a name of 1 to 200 characters.");
            if (studentNumber is null)
                return Invalid(prefix + "Enter the college-issued student ID (up to 64 characters).");
            if (!departments.ContainsKey(row.DepartmentId)) return Invalid(prefix + "Choose a valid department.");
            if (!emails.Add(normalized)) return Invalid(prefix + "Duplicate email in the workbook.");
            if (!studentNumbers.Add(studentNumber)) return Invalid(prefix + "Duplicate student ID in the workbook.");
            students.Add(new StudentRosterEntry
            {
                StudentNumber = studentNumber, DisplayName = name, Email = email, NormalizedEmail = normalized,
                DepartmentId = row.DepartmentId
            });
        }

        var existing = await database.Query<StudentRosterEntry>().AsNoTracking()
            .Where(item => studentNumbers.Contains(item.StudentNumber) || emails.Contains(item.NormalizedEmail))
            .Select(item => new { item.StudentNumber, item.Email, item.NormalizedEmail }).ToArrayAsync(cancellationToken);
        foreach (var entry in existing)
        {
            if (studentNumbers.Contains(entry.StudentNumber)) return Conflict($"Student ID {entry.StudentNumber} is already on the roster.");
            if (emails.Contains(entry.NormalizedEmail)) return Conflict($"{entry.Email} already has a student roster entry.");
        }

        foreach (var student in students) database.Add(student);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException error) when (error.Error == PersistenceError.Duplicate)
        {
            return Conflict("A student ID or email was just added to the roster. Refresh and check for duplicates.");
        }
        catch (PersistenceException error) when (error.Error == PersistenceError.MissingReference)
        {
            return Conflict("The department changed. Refresh and try again.");
        }

        if (importing) return Success(new { Count = students.Count });
        var entity = students[0];
        return Created(new { entity.StudentNumber, entity.DisplayName, entity.Email, entity.DepartmentId,
            DepartmentName = departments[entity.DepartmentId] }, entity.StudentNumber);
    }

    public sealed record CreateRequest(string? StudentNumber, string? DisplayName, string? Email, Guid DepartmentId);
}
