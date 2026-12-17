using System.Security.Cryptography;
using System.Text;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class StaffInvitationService(IWorkflowStore database, IPasswordHashService passwords, IStaffInvitationMailer mail)
{
    private const string Unavailable = "This invitation is invalid, expired, or already used. Ask your administrator for a new invitation.";

    public async Task<WorkflowResult> ListAsync(CancellationToken cancellationToken)
    {
        var invites = await (from invite in database.Query<StaffInvitation>().AsNoTracking()
            join department in database.Query<Department>() on invite.DepartmentId equals department.Id into departments
            from department in departments.DefaultIfEmpty()
            orderby invite.ExpiresAt descending
            select new { Invitation = invite, DepartmentName = department == null ? null : department.Name })
            .ToArrayAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        return Success(invites.Select(result =>
        {
            var item = result.Invitation;
            return new { item.Id, item.Email, item.DepartmentId, result.DepartmentName, item.ExpiresAt,
                Status = item.AcceptedAt.HasValue ? "Accepted" : item.TokenHash is null ? "Cancelled" :
                    item.ExpiresAt <= now ? "Expired" : "Pending" };
        }));
    }

    public async Task<WorkflowResult> InviteAsync(string? email, Guid? departmentId, CancellationToken cancellationToken)
    {
        var normalized = AccountLogin.NormalizeEmail(email);
        if (normalized is null) return Invalid("Enter a valid staff email address.");
        if (!mail.IsEnabled) return Retry("Staff invitation email is not configured.");

        if (departmentId.HasValue && !await database.Query<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken))
            return Invalid("Choose a valid department.");

        if (await AccountExistsAsync(normalized, cancellationToken))
            return Conflict("This email already has a CGMS account. Assign its department and roles from User management.");

        var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.NormalizedEmail == normalized, cancellationToken);
        if (item?.AcceptedAt is not null) return Conflict("This invitation has already been accepted.");
        if (item is null)
        {
            item = new StaffInvitation { Email = email!.Trim(), NormalizedEmail = normalized };
            database.Add(item);
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        item.DepartmentId = departmentId;
        item.TokenHash = Hash(token);
        item.ExpiresAt = DateTimeOffset.UtcNow.AddHours(24);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException error) when (error.Error is PersistenceError.ConcurrentWrite or PersistenceError.Duplicate)
        {
            return Conflict("The invitation changed. Refresh and try again.");
        }

        if (!await mail.SendAsync(item.Email, token, cancellationToken))
            return Retry("Email delivery could not be confirmed. Resend the invitation to issue a new link.");

        return Success(new { item.Email });
    }

    public async Task<WorkflowResult> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.Id == id, cancellationToken);
        if (item is null) return Missing();
        if (item.AcceptedAt is not null) return Conflict("An accepted invitation cannot be cancelled.");

        item.TokenHash = null;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException error) when (error.Error == PersistenceError.ConcurrentWrite)
        {
            return Conflict("The invitation changed. Refresh and try again.");
        }
        return Success(new { item.Id });
    }

    public async Task<WorkflowResult> AcceptAsync(string? token, string? displayName, string? password, CancellationToken cancellationToken)
    {
        if (token?.Length != 64) return Invalid(Unavailable);
        var name = displayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200)
            return Invalid("Enter a name of 1 to 200 characters.");
        if (!AccountLogin.IsValidPassword(password)) return Invalid(AccountLogin.PasswordLengthError);

        var hash = Hash(token);
        var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.TokenHash == hash, cancellationToken);
        if (item is null || item.AcceptedAt.HasValue || item.ExpiresAt <= DateTimeOffset.UtcNow ||
            await AccountExistsAsync(item.NormalizedEmail, cancellationToken))
            return Invalid(Unavailable);

        var user = new User
        {
            Email = item.Email, NormalizedEmail = item.NormalizedEmail, DisplayName = name, DepartmentId = item.DepartmentId
        };
        user.PasswordHash = passwords.Hash(user, password);
        item.AcceptedAt = DateTimeOffset.UtcNow;
        item.TokenHash = null;
        database.Add(user);

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (PersistenceException error) when (error.Error is PersistenceError.Duplicate or PersistenceError.ConcurrentWrite)
        {
            return Invalid(Unavailable);
        }
        return Success(new { Message = "Your account is ready. Sign in with your email and password." });
    }

    private Task<bool> AccountExistsAsync(string normalized, CancellationToken cancellationToken) =>
        database.Query<User>().AsNoTracking().AnyAsync(
            user => user.NormalizedEmail == normalized || user.Email.ToUpper() == normalized, cancellationToken);

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
