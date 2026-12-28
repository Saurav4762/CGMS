using System.Globalization;
using System.Security.Cryptography;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CGMS.Application.Features.Authentication;

public sealed class StudentVerificationService(IWorkflowStore database, IPasswordHashService hashes, IStudentVerificationMailer mail, TimeProvider clock)
{
    private const int AttemptsPerCode = 10;

    public bool IsEnabled => mail.IsEnabled;

    public async Task RequestCodeAsync(string studentNumber, CancellationToken cancellationToken)
    {
        var student = await FindAsync(studentNumber, cancellationToken);
        var now = clock.GetUtcNow();
        if (student is null || student.CodeRequestedAt > now.AddMinutes(-1)) return;

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        student.CodeRequestedAt = now;
        student.CodeHash = hashes.Hash(code);
        student.FailedAttempts = 0;
        if (await TrySaveAsync(student, cancellationToken))
            await mail.SendCodeAsync(student.Email, code, cancellationToken);
    }

    public async Task<(Guid StudentId, Guid SessionId)?> VerifyAsync(string studentNumber, string code, Func<DateTimeOffset, bool> allowAttempt, CancellationToken cancellationToken)
    {
        var student = await FindAsync(studentNumber, cancellationToken);
        if (student is null || student.CodeHash is null ||
            student.CodeRequestedAt is not { } issued || issued <= clock.GetUtcNow().AddMinutes(-10) ||
            student.FailedAttempts >= AttemptsPerCode || !allowAttempt(issued))
            return null;

        // Reserve an attempt atomically before checking the hash. The version binds it to this issuance.
        var reserved = await database.Query<StudentRosterEntry>()
            .Where(item => item.Id == student.Id && !item.Archived &&
                item.VerificationVersion == student.VerificationVersion && item.CodeHash != null &&
                item.FailedAttempts < AttemptsPerCode)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.FailedAttempts, item => item.FailedAttempts + 1),
                cancellationToken);
        if (reserved == 0) return null;

        if (!hashes.Verify(student.CodeHash, code)) return null;
        student.CodeHash = null;
        student.SessionId = Guid.NewGuid();
        student.SessionLastSeenAt = clock.GetUtcNow();
        return await TrySaveAsync(student, cancellationToken)
            ? (student.Id, student.SessionId!.Value) : null;
    }

    public async Task<(RoleScope Scope, DateTimeOffset IdleDeadline)?> GetSessionAsync(
        Guid studentId, Guid sessionId, TimeSpan idle, bool touch, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var active = database.Query<StudentRosterEntry>().Where(s => !s.Archived && s.Id == studentId &&
            s.SessionId == sessionId && s.SessionLastSeenAt > now - idle);
        // Passive session checks must never extend activity. Never revive an expired or revoked session.
        if (touch)
            await active.Where(s => s.SessionLastSeenAt < now).ExecuteUpdateAsync(
                set => set.SetProperty(s => s.SessionLastSeenAt, now), cancellationToken);
        var student = await active.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (student?.SessionLastSeenAt is not { } seen) return null;
        return (new RoleScope(student.Id, student.DisplayName, false, [student.DepartmentId]), seen + idle);
    }

    public Task RevokeAsync(Guid studentId, Guid sessionId, CancellationToken cancellationToken) =>
        database.Query<StudentRosterEntry>().Where(s => s.Id == studentId && s.SessionId == sessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.SessionId, (Guid?)null)
                .SetProperty(s => s.SessionLastSeenAt, (DateTimeOffset?)null), cancellationToken);

    private Task<StudentRosterEntry?> FindAsync(string studentNumber, CancellationToken cancellationToken) =>
        database.Query<StudentRosterEntry>().SingleOrDefaultAsync(item => !item.Archived && item.StudentNumber == studentNumber, cancellationToken);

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
