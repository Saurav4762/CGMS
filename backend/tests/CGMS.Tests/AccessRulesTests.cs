using System.Text.Json;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Administration;
using CGMS.Application.Features.Authentication;
using CGMS.Application.Features.Compliance;
using CGMS.Application.Features.Grievances;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace CGMS.Tests;

public sealed class AccessRulesTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task CleanDatabaseHasNoPendingMigrationsAndContainsRequiredRoles()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Contains(await db.Roles.ToArrayAsync(), role => role.Name == RoleNames.SystemAdministrator);
        Assert.Single(await db.WorkflowDeadlinePolicies.ToArrayAsync());
    }

    [Fact]
    public async Task ProposalAuthorCannotReviewItAndAnotherReviewerCanApprove()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var department = NewDepartment(db);
        var author = NewUser(db, department.Id);
        var reviewer = NewUser(db, department.Id);
        await GrantAsync(db, author, RoleNames.CaseOfficer, department.Id);
        await GrantAsync(db, author, RoleNames.GrievanceReviewer, department.Id);
        await GrantAsync(db, reviewer, RoleNames.GrievanceReviewer, department.Id);
        var grievance = new Grievance
        {
            Id = Guid.NewGuid(), FilerId = reviewer.Id, DepartmentId = department.Id,
            Reference = $"GRV-{Guid.NewGuid():N}".ToUpperInvariant(), Subject = "Library test", Description = "Sample grievance",
            Status = GrievanceStatus.AwaitingReview
        };
        var proposal = new GrievanceOutcomeProposal
        {
            Id = Guid.NewGuid(), GrievanceId = grievance.Id, ProposedById = author.Id,
            Text = "Correct the library record.", SubmittedAt = DateTimeOffset.UtcNow
        };
        db.AddRange(grievance, proposal);
        await db.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<GrievanceReviewService>();
        var authorScope = ForDepartment(author, department);
        Assert.DoesNotContain(grievance.Reference, Json(await service.GetQueueAsync(authorScope, default)).GetRawText());
        Assert.Equal(WorkflowOutcome.Missing, (await service.GetReviewAsync(authorScope, grievance.Reference, default)).Outcome);
        var decision = new GrievanceReviewService.DecisionRequest(proposal.Id, true, null);
        Assert.Equal(WorkflowOutcome.Missing, (await service.DecideAsync(authorScope, grievance.Reference, decision, default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded,
            (await service.DecideAsync(ForDepartment(reviewer, department), grievance.Reference, decision, default)).Outcome);
        var saved = await db.Set<GrievanceOutcomeReview>().SingleAsync(item => item.ProposalId == proposal.Id);
        Assert.Equal(reviewer.Id, saved.ReviewerId);
        var closure = scope.ServiceProvider.GetRequiredService<GrievanceClosureService>();
        var independent = ForDepartment(reviewer, department);
        var reference = grievance.Reference;
        Assert.DoesNotContain(reference, Json(await closure.GetQueueAsync(authorScope, default)).GetRawText());
        Assert.Equal(WorkflowOutcome.Missing, (await closure.GetCaseAsync(authorScope, reference, default)).Outcome);
        Assert.NotEqual(WorkflowOutcome.Succeeded, (await closure.ShareAsync(authorScope, reference, new(saved.Id, "Rejected"), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await closure.ShareAsync(independent, reference, new(saved.Id, proposal.Text), default)).Outcome);
        Assert.NotEqual(WorkflowOutcome.Succeeded, (await closure.CloseAsync(authorScope, reference, new(saved.Id), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await closure.CloseAsync(independent, reference, new(saved.Id), default)).Outcome);
    }

    [Fact]
    public async Task AssignmentRequiresAnEligibleOwnerAndOpenTasksCanBeReassigned()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var department = NewDepartment(db);
        var elsewhere = NewDepartment(db);
        var manager = NewUser(db, department.Id);
        var legacyOwner = NewUser(db, department.Id);
        var scopedOwner = NewUser(db, elsewhere.Id);
        var globalOwner = NewUser(db, null);
        var wrongScope = NewUser(db, department.Id);
        await GrantAsync(db, scopedOwner, RoleNames.ComplianceOwner, department.Id);
        await GrantAsync(db, globalOwner, RoleNames.ComplianceOwner, null);
        await GrantAsync(db, wrongScope, RoleNames.ComplianceOwner, elsewhere.Id);
        var obligation = new ComplianceObligation
        {
            Id = Guid.NewGuid(), DepartmentId = department.Id, Title = "Test obligation", Description = "Test assignment"
        };
        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2);
        var task = new ComplianceTask { Id = Guid.NewGuid(), OwnerId = legacyOwner.Id,
            ObligationId = obligation.Id, DueDate = dueDate, ProgressNote = "Keep this note." };
        db.AddRange(obligation, task);
        await db.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<ComplianceObligationService>();
        var role = ForDepartment(manager, department);
        Assert.Equal(WorkflowOutcome.Invalid, (await service.AssignTaskAsync(role, obligation.Id,
            new(scopedOwner.Id, dueDate.AddDays(-3)), default)).Outcome);
        var register = Json(await service.GetRegisterAsync(role, default));
        var assignees = register.GetProperty("assignees").EnumerateArray().Select(item => item.GetProperty("id").GetGuid());
        Assert.Equal(new[] { scopedOwner.Id, globalOwner.Id }.Order(), assignees.Order());
        foreach (var ineligible in new[] { legacyOwner, wrongScope })
            Assert.Equal(WorkflowOutcome.Invalid,
                (await service.AssignTaskAsync(role, obligation.Id, new(ineligible.Id, dueDate), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Created,
            (await service.AssignTaskAsync(role, obligation.Id, new(scopedOwner.Id, dueDate), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded,
            (await service.ReassignTaskAsync(role, obligation.Id, task.Id, new(globalOwner.Id), default)).Outcome);
        var reassigned = await db.ComplianceTasks.AsNoTracking().SingleAsync(item => item.Id == task.Id);
        Assert.Equal(globalOwner.Id, reassigned.OwnerId);
        Assert.Equal(dueDate, reassigned.DueDate);
        Assert.Equal("Keep this note.", reassigned.ProgressNote);
        task.ProgressNote = "Update started before reassignment.";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task StaffRoleRemovalAndDeactivationPreserveHistoryAndBlockAccess()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var department = NewDepartment(db);
        var other = NewDepartment(db);
        var admin = NewUser(db, null);
        var member = NewUser(db, department.Id);
        var adminRoleId = await GrantAsync(db, admin, RoleNames.SystemAdministrator, null);
        var ownerRoleId = await GrantAsync(db, member, RoleNames.ComplianceOwner, department.Id);
        await GrantAsync(db, member, RoleNames.ComplianceOwner, other.Id);
        await db.SaveChangesAsync();

        var adminService = scope.ServiceProvider.GetRequiredService<AdministrationService>();
        var authentication = scope.ServiceProvider.GetRequiredService<AccountAuthenticationService>();
        var actor = new RoleScope(admin.Id, admin.DisplayName, true, []);
        Assert.Equal(WorkflowOutcome.Denied, (await adminService.SetStaffActiveAsync(actor, admin.Id, new(false), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Denied, (await adminService.RevokeRoleAsync(actor, admin.Id, new(adminRoleId, null), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded,
            (await adminService.RevokeRoleAsync(actor, member.Id, new(ownerRoleId, department.Id), default)).Outcome);
        var remaining = Assert.Single(await authentication.GetGrantsAsync(member.Id, default));
        Assert.Equal(other.Id, remaining.DepartmentId);
        Assert.Equal(WorkflowOutcome.Succeeded, (await adminService.SetStaffActiveAsync(actor, member.Id, new(false), default)).Outcome);
        Assert.Null(await authentication.GetActiveAccountAsync(member.Id, null, default));
        Assert.Equal(WorkflowOutcome.Succeeded, (await adminService.SetStaffActiveAsync(actor, member.Id, new(true), default)).Outcome);
        Assert.NotNull(await authentication.GetActiveAccountAsync(member.Id, null, default));
        Assert.Equal(3, await db.WorkflowAuditEvents.CountAsync(item =>
            item.Reference == member.Id.ToString() && item.Workflow == "administration" && item.ActorId == admin.Id));
    }

    [Fact]
    public void TrackedApplicationSettingsHaveNoDatabasePassword()
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TrackedAppSettings.json")));
        if (!config.RootElement.TryGetProperty("ConnectionStrings", out var strings)) return;
        foreach (var entry in strings.EnumerateObject())
        {
            var value = entry.Value.GetString();
            if (string.IsNullOrWhiteSpace(value)) continue;
            var connection = new NpgsqlConnectionStringBuilder(value);
            Assert.True(string.IsNullOrEmpty(connection.Password), "Keep database passwords in deployment secrets or .NET user secrets.");
        }
    }

    private static Department NewDepartment(CgmsDbContext db)
    {
        var department = new Department { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") };
        db.Add(department);
        return department;
    }

    private static User NewUser(CgmsDbContext db, Guid? departmentId)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        var user = new User { Id = Guid.NewGuid(), DisplayName = email, Email = email,
            NormalizedEmail = email.ToUpperInvariant(), DepartmentId = departmentId, PasswordHash = "test-only" };
        db.Add(user);
        return user;
    }

    private static async Task<Guid> GrantAsync(CgmsDbContext db, User user, string name, Guid? departmentId)
    {
        var role = await db.Roles.SingleAsync(item => item.Name == name);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id, DepartmentId = departmentId });
        return role.Id;
    }

    private static RoleScope ForDepartment(User user, Department department) =>
        new(user.Id, user.DisplayName, false, [department.Id]);

    private static JsonElement Json(WorkflowResult result) =>
        JsonSerializer.SerializeToElement(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
