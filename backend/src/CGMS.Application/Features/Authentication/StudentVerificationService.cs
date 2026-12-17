using System.Globalization;
using System.Security.Cryptography;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class StudentVerificationService(IWorkflowStore database, IPasswordHashService hashes, IStudentVerificationMailer mail)
{
    private static readonly User CodeSubject = new() { Email = "", DisplayName = "" };

    public bool IsEnabled => mail.IsEnabled;

    public async Task RequestCodeAsync(int studentNumber, CancellationToken cancellationToken)
    {
        var student = await FindAsync(studentNumber, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        if (student is null || student.CodeRequestedAt > now.AddMinutes(-1)) return;

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        student.CodeRequestedAt = now;
        student.CodeHash = hashes.Hash(CodeSubject, code);
        student.FailedAttempts = 0;
        if (await TrySaveAsync(student, cancellationToken))
            await mail.SendCodeAsync(student.Email, code, cancellationToken);
    }

    public async Task<Guid?> VerifyAsync(int studentNumber, string code, CancellationToken cancellationToken)
    {
        var student = await FindAsync(studentNumber, cancellationToken);
        if (student is null || student.CodeHash is null ||
            student.CodeRequestedAt <= DateTimeOffset.UtcNow.AddMinutes(-10) || student.FailedAttempts >= 5)
            return null;

        var matches = hashes.Verify(CodeSubject, student.CodeHash, code);
        if (matches) student.CodeHash = null;
        else student.FailedAttempts++;
        return await TrySaveAsync(student, cancellationToken) && matches ? student.Id : null;
    }

    public async Task<RoleScope?> GetScopeAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var student = await database.Query<StudentRosterEntry>().AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == studentId, cancellationToken);
        return student is null ? null : new(student.Id, student.DisplayName, false, [student.DepartmentId]);
    }

    private Task<StudentRosterEntry?> FindAsync(int studentNumber, CancellationToken cancellationToken) =>
        database.Query<StudentRosterEntry>().SingleOrDefaultAsync(item => item.StudentNumber == studentNumber, cancellationToken);

    private async Task<bool> TrySaveAsync(StudentRosterEntry student, CancellationToken cancellationToken)
    {
        student.VerificationVersion = Guid.NewGuid();
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (PersistenceException error) when (error.Error == PersistenceError.ConcurrentWrite)
        {
            return false;
        }
    }
}
