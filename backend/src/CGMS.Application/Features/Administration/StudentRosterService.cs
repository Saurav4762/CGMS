using CGMS.Application.Common.Interfaces;
using CGMS.Application.Features.Audit;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class StudentRosterService(IWorkflowStore database, WorkflowAuditService audit)
{
    public static IReadOnlyList<string> Faculties { get; } = Array.AsReadOnly(new[] { "BCA-IT", "MCA-IT", "BBA", "MBA", "BIT" });

    public async Task<WorkflowResult> ListAsync(CancellationToken cancellationToken, bool archived = false) =>
        Success(await database.Query<StudentRosterEntry>().AsNoTracking().Where(s => s.Archived == archived).OrderBy(student => student.StudentNumber)
            .Select(student => new { student.Id, student.StudentNumber, student.DisplayName, student.Email, student.Faculty })
            .ToArrayAsync(cancellationToken));

    public Task<WorkflowResult> AddAsync(CreateRequest request, CancellationToken cancellationToken) =>
        SaveAsync([request], false, cancellationToken);

    public Task<WorkflowResult> ImportAsync(CreateRequest[] rows, CancellationToken cancellationToken) =>
        SaveAsync(rows, true, cancellationToken);

    private async Task<WorkflowResult> SaveAsync(CreateRequest[] rows, bool importing, CancellationToken cancellationToken)
    {
        if (rows.Length is < 1 or > 9000) return Invalid("Provide 1 to 9,000 students.");
        // Faculty identifies the academic program. Student Affairs handles grievances without a category route.
        var routingDepartment = await database.Query<Department>().Where(item => item.Name == "Student Affairs")
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (routingDepartment is null) return Conflict("Create a Student Affairs department before adding students.");
        var students = new List<StudentRosterEntry>();
        var emails = new HashSet<string>();
        var studentNumbers = new HashSet<string>();
        foreach (var row in rows)
        {
            var email = row?.Email?.Trim();
            var normalized = AccountLogin.NormalizeEmail(email);
            var name = row?.DisplayName?.Trim();
            var studentNumber = StudentRosterEntry.NormalizeStudentNumber(row?.StudentNumber);
            var faculty = Faculties.FirstOrDefault(option => option.Equals(row?.Faculty?.Trim(), StringComparison.OrdinalIgnoreCase));
            var prefix = importing ? $"Student {students.Count + 1}: " : "";
            if (row is null || normalized is null || email is null || string.IsNullOrEmpty(name) ||
                name.Length > 200 || name.Contains('\0'))
                return Invalid(prefix + "Enter a valid student email and a name of 1 to 200 characters.");
            if (studentNumber is null)
                return Invalid(prefix + "Enter the college-issued student ID (up to 64 characters).");
            if (faculty is null) return Invalid(prefix + "Choose a valid faculty.");
            if (!emails.Add(normalized)) return Invalid(prefix + "Duplicate email in the workbook.");
            if (!studentNumbers.Add(studentNumber)) return Invalid(prefix + "Duplicate student ID in the workbook.");
            students.Add(new StudentRosterEntry
            {
                StudentNumber = studentNumber, DisplayName = name, Email = email, NormalizedEmail = normalized,
                Faculty = faculty, DepartmentId = routingDepartment.Value
            });
        }

        var existing = await database.Query<StudentRosterEntry>().AsNoTracking()
            .Where(item => studentNumbers.Contains(item.StudentNumber) || emails.Contains(item.NormalizedEmail))
            .Select(item => new { item.StudentNumber, item.Email, item.NormalizedEmail, item.Archived }).ToArrayAsync(cancellationToken);
        foreach (var entry in existing)
        {
            if (entry.Archived) return Conflict("That student ID or email belongs to an archived student.");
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
        return Created(new { entity.Id, entity.StudentNumber, entity.DisplayName, entity.Email, entity.Faculty }, entity.StudentNumber);
    }

    public async Task<WorkflowResult> ChangeAsync(RoleScope actor, Guid id, CreateRequest? request, CancellationToken token)
    {
        var row = await database.Query<StudentRosterEntry>().SingleOrDefaultAsync(s => s.Id == id && !s.Archived, token);
        if (row is null) return Missing("This student is no longer on the active roster.");
        if (request is null)
        {
            // Retain the original identity for case history and prevent ID reuse.
            audit.Record(actor, "administration", "Student archived", "Student", id.ToString(),
                new WorkflowAuditService.Change("Student ID", row.StudentNumber));
            row.Archived = true;
        }
        else
        {
            var email = request.Email?.Trim();
            var normalized = AccountLogin.NormalizeEmail(email);
            var name = request.DisplayName?.Trim();
            var faculty = Faculties.FirstOrDefault(f => f.Equals(request.Faculty?.Trim(), StringComparison.OrdinalIgnoreCase));
            var number = StudentRosterEntry.NormalizeStudentNumber(request.StudentNumber);
            if (normalized is null || email is null || number is null || faculty is null ||
                name is not { Length: > 0 and <= 200 } || name.Contains('\0'))
                return Invalid("Check the student ID, name, email and faculty.");
            WorkflowAuditService.Change[] fields =
            [
                new("Student ID", number, row.StudentNumber), new("Name", name, row.DisplayName),
                new("Email", email, row.Email), new("Faculty", faculty, row.Faculty)
            ];
            var changes = fields.Where(field => field.NewValue != field.PreviousValue).ToArray();
            if (changes.Length == 0)
                return Success(new { row.Id, row.StudentNumber, row.DisplayName, row.Email, row.Faculty });

            audit.Record(actor, "administration", "Student roster entry edited", "Student", id.ToString(), changes);
            row.StudentNumber = number;
            row.Email = email;
            row.NormalizedEmail = normalized;
            row.DisplayName = name;
            row.Faculty = faculty;
        }
        row.SessionId = null;
        row.SessionLastSeenAt = null;
        row.CodeHash = null;
        row.CodeRequestedAt = null;
        row.VerificationVersion = Guid.NewGuid();
        try { await database.SaveChangesAsync(token); }
        catch (PersistenceException e) when (e.Error == PersistenceError.Duplicate)
        {
            return Conflict("That student ID or email is already reserved.");
        }
        catch (PersistenceException e) when (e.Error == PersistenceError.ConcurrentWrite)
        {
            return Conflict("The student changed. Refresh and try again.");
        }
        return Success(new { row.Id, row.StudentNumber, row.DisplayName, row.Email, row.Faculty });
    }

    public async Task<WorkflowResult> RestoreAsync(RoleScope actor, Guid id, CancellationToken token)
    {
        var row = await database.Query<StudentRosterEntry>().SingleOrDefaultAsync(s => s.Id == id && s.Archived, token);
        if (row is null) return Missing("No archived entry found.");
        row.Archived = false;
        row.VerificationVersion = Guid.NewGuid();
        audit.Record(actor, "administration", "Student restored", "Student", id.ToString(),
            new WorkflowAuditService.Change("Student ID", row.StudentNumber));
        try { await database.SaveChangesAsync(token); }
        catch (PersistenceException e) when (e.Error == PersistenceError.ConcurrentWrite)
        {
            return Conflict("The entry changed. Refresh the roster.");
        }
        return Success(new { row.Id });
    }

    public sealed record CreateRequest(string? StudentNumber, string? DisplayName, string? Email, string? Faculty);
}
