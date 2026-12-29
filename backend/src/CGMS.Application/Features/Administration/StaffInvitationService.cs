using System.Data;
using System.Security.Cryptography;
using System.Text;
using CGMS.Application.Common.Interfaces;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Authentication;
using CGMS.Application.Features.Audit;
using CGMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Administration;

public sealed class StaffInvitationService(IWorkflowStore database, IPasswordHashService passwords, IStaffInvitationMailer mail,
    WorkflowAuditService audit)
{
    private const string Unavailable = "This invitation is invalid, expired, or already used. Ask your administrator for a new invitation.";

    public async Task<WorkflowResult> ListAsync(CancellationToken cancellationToken)
    {
        var invites = await (from invite in database.Query<StaffInvitation>().AsNoTracking()
            join department in database.Query<Department>() on invite.DepartmentId equals department.Id into departments
            from department in departments.DefaultIfEmpty()
            join role in database.Query<Role>() on invite.RoleId equals role.Id into roles
            from role in roles.DefaultIfEmpty()
            where !invite.GrantsSystemAdministrator
            orderby invite.ExpiresAt descending
            select new { Invitation = invite, DepartmentName = department == null ? null : department.Name,
                RoleName = role == null ? null : role.Name })
            .ToArrayAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        return Success(invites.Select(result =>
        {
            var item = result.Invitation;
            return new { item.Id, item.Email, item.DepartmentId, result.DepartmentName, item.RoleId, result.RoleName, item.ExpiresAt,
                Status = item.AcceptedAt.HasValue ? "Accepted" : item.TokenHash is null ? "Cancelled" :
                    item.ExpiresAt <= now ? "Expired" : "Pending" };
        }));
    }

    public async Task<WorkflowResult> InviteAsync(string? email, Guid? departmentId, CancellationToken cancellationToken,
        bool grantsSystemAdministrator = false, Guid? roleId = null, RoleScope? actor = null)
    {
        var normalized = AccountLogin.NormalizeEmail(email);
        if (normalized is null) return Invalid("Enter a valid staff email address.");
        if (!mail.IsEnabled) return Retry("Staff invitation email is not configured.");

        if (departmentId.HasValue && !await database.Query<Department>().AnyAsync(department => department.Id == departmentId, cancellationToken))
            return Invalid("Choose a valid department.");

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        try
        {
            if (roleId is { } role && (grantsSystemAdministrator || !await IsStaffRoleAsync(role, cancellationToken)))
                return Invalid("Choose a role that can be assigned to staff.");
            if (await AccountExistsAsync(normalized, cancellationToken))
                return Conflict("This email already has a CGMS account. Assign its department and roles from User management.");

            var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.NormalizedEmail == normalized, cancellationToken);
            if (!grantsSystemAdministrator && item?.GrantsSystemAdministrator == true)
                return Conflict("This email is managed by the Super Admin.");
            if (item?.AcceptedAt is not null) return Conflict("This invitation has already been accepted.");
            if (item is null)
            {
                item = new StaffInvitation { Email = email!.Trim(), NormalizedEmail = normalized };
                database.Add(item);
            }

            if (grantsSystemAdministrator)
            {
                var olderInvitations = await database.Query<StaffInvitation>()
                    .Where(invite => invite.GrantsSystemAdministrator && invite.TokenHash != null && invite.Id != item.Id)
                    .ToListAsync(cancellationToken);
                foreach (var olderInvitation in olderInvitations) olderInvitation.TokenHash = null;
            }
            item.GrantsSystemAdministrator = grantsSystemAdministrator;
            item.DepartmentId = departmentId;
            item.RoleId = roleId;
            item.TokenHash = Hash(token);
            item.ExpiresAt = DateTimeOffset.UtcNow.AddHours(24);
            if (actor is not null)
                RecordInvitation(actor, item, grantsSystemAdministrator ? "Administrator invitation issued" : "Staff invitation issued");
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PersistenceException error) when (IsInvitationConflict(error))
        {
            return Conflict("The invitation changed. Refresh and try again.");
        }

        if (!await mail.SendAsync(email!.Trim(), token, cancellationToken))
            return Retry("Email delivery could not be confirmed. Resend the invitation to issue a new link.");

        return Success(new { Email = email!.Trim() });
    }

    public async Task<WorkflowResult> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.Id == id, cancellationToken);
        if (item is null || item.GrantsSystemAdministrator) return Missing();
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
        await using var transaction = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.Serializable);
        try
        {
            var item = await database.Query<StaffInvitation>().SingleOrDefaultAsync(invite => invite.TokenHash == hash, cancellationToken);
            if (item is null || item.AcceptedAt.HasValue || item.ExpiresAt <= DateTimeOffset.UtcNow ||
                await AccountExistsAsync(item.NormalizedEmail, cancellationToken))
                return Invalid(Unavailable);

            var user = new User
            {
                Email = item.Email, NormalizedEmail = item.NormalizedEmail, DisplayName = name, DepartmentId = item.DepartmentId
            };
            user.PasswordHash = passwords.Hash(password);
            item.AcceptedAt = DateTimeOffset.UtcNow;
            item.TokenHash = null;
            database.Add(user);

            if (item.GrantsSystemAdministrator)
            {
                var role = await database.Query<Role>().SingleOrDefaultAsync(
                    role => role.Name == RoleNames.SystemAdministrator, cancellationToken);
                if (role is null) return Retry("The System Administrator role is missing. Apply the CGMS migrations.");

                var priorGrants = await database.Query<UserRole>().Where(grant => grant.RoleId == role.Id)
                    .ToListAsync(cancellationToken);
                foreach (var priorGrant in priorGrants) database.Remove(priorGrant);
                database.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            }
            else if (item.RoleId is { } role)
            {
                if (!await IsStaffRoleAsync(role, cancellationToken))
                    return Invalid(Unavailable);
                database.Add(new UserRole { UserId = user.Id, RoleId = role, DepartmentId = item.DepartmentId });
            }
            RecordInvitation(new RoleScope(user.Id, user.DisplayName, false, []), item,
                item.GrantsSystemAdministrator ? "Administrator invitation accepted" : "Staff invitation accepted");
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PersistenceException error) when (IsInvitationConflict(error))
        {
            return Invalid(Unavailable);
        }
        return Success(new { Message = "Your account is ready. Sign in with your email and password." });
    }

    private static bool IsInvitationConflict(PersistenceException error) =>
        error.Error is PersistenceError.Duplicate or PersistenceError.ConcurrentWrite or PersistenceError.SerializationConflict;

    private Task<bool> AccountExistsAsync(string normalized, CancellationToken cancellationToken) =>
        AccountLogin.EmailExistsAsync(database, normalized, cancellationToken);

    private Task<bool> IsStaffRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
        database.Query<Role>().AnyAsync(role => role.Id == roleId && role.Name != RoleNames.SuperAdmin &&
            role.Name != RoleNames.SystemAdministrator && role.Name != RoleNames.Auditor, cancellationToken);

    private void RecordInvitation(RoleScope actor, StaffInvitation invitation, string action) =>
        audit.Record(actor, invitation.GrantsSystemAdministrator ? WorkflowAuditService.PlatformWorkflow : "administration",
            action, "Invitation", invitation.Id.ToString(), new WorkflowAuditService.Change("Email", invitation.Email));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
