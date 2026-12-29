using System.Text.Json;
using CGMS.Application.Common.Models;
using CGMS.Application.Features.Administration;
using CGMS.Application.Features.Audit;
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
        Assert.Equal(WorkflowOutcome.Missing, (await service.GetHistoryAsync(authorScope, grievance.Reference, null, default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded,
            (await service.GetHistoryAsync(ForDepartment(reviewer, department), grievance.Reference, null, default)).Outcome);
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
        Assert.Equal(WorkflowOutcome.Missing, (await closure.ShareAsync(authorScope, reference, new(saved.Id, "Rejected"), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await closure.ShareAsync(independent, reference, new(saved.Id, proposal.Text), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Missing, (await closure.CloseAsync(authorScope, reference, new(saved.Id), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await closure.CloseAsync(independent, reference, new(saved.Id), default)).Outcome);
    }

    [Fact]
    public async Task RoleAuditLogsLimitRecordsAndHideInternalFilerDetails()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var unit = NewDepartment(db);
        var otherUnit = NewDepartment(db);
        var person = NewUser(db, unit.Id);
        var other = NewUser(db, unit.Id);
        var actor = ForDepartment(person, unit);
        var ownCase = new Grievance { FilerId = person.Id, DepartmentId = unit.Id,
            Reference = Guid.NewGuid().ToString("N"), Subject = "Own case", Description = "Test case" };
        var otherCase = new Grievance { FilerId = other.Id, DepartmentId = unit.Id,
            Reference = Guid.NewGuid().ToString("N"), Subject = "Other case", Description = "Test case" };
        var obligation = new ComplianceObligation { Id = Guid.NewGuid(), DepartmentId = unit.Id, Title = "Internal obligation", Description = "Test" };
        var external = new ComplianceObligation { Id = Guid.NewGuid(), DepartmentId = otherUnit.Id, Title = "External obligation", Description = "Test" };
        ComplianceTask TaskFor(User owner, ComplianceObligation item) =>
            new() { Id = Guid.NewGuid(), OwnerId = owner.Id, ObligationId = item.Id, DueDate = DateOnly.FromDateTime(DateTime.UtcNow) };
        var assigned = TaskFor(person, obligation);
        var colleague = TaskFor(other, obligation);
        var outside = TaskFor(person, external);
        db.AddRange(ownCase, otherCase, obligation, external, assigned, colleague, outside);
        db.Add(new GrievanceAssignment { GrievanceId = ownCase.Id, AssigneeId = person.Id, AssignedById = other.Id, Kind = GrievanceAssignmentKind.CaseOfficer });
        db.Add(new GrievanceOutcomeProposal { GrievanceId = ownCase.Id, ProposedById = person.Id, Text = "Private proposal" });
        db.Add(new GrievanceOutcomeProposal { GrievanceId = otherCase.Id, ProposedById = other.Id, Text = "Another proposal" });

        void Log(string workflow, string type, string reference, string action) =>
            db.Add(new WorkflowAuditEvent { ActorId = other.Id, ActorName = "Private staff name", Workflow = workflow,
                TargetType = type, Reference = reference, Action = action, Changes = """[{"field":"Staff","newValue":"Private value"}]""" });
        Log("grievance", "Case", ownCase.Reference, "Grievance submitted");
        Log("grievance", "Case", ownCase.Reference, "Investigation note added");
        Log("grievance", "Case", otherCase.Reference, "Grievance submitted");
        Log("compliance", "Task", assigned.Id.ToString(), "Task assigned");
        Log("compliance", "Task", colleague.Id.ToString(), "Task assigned");
        Log("compliance", "Task", outside.Id.ToString(), "Task assigned");
        Log("compliance", "Obligation", obligation.Id.ToString(), "Obligation created");
        Log("platform", "Invitation", Guid.NewGuid().ToString(), "Administrator invitation issued");
        await db.SaveChangesAsync();

        var audit = scope.ServiceProvider.GetRequiredService<WorkflowAuditService>();
        async Task<JsonElement[]> Events(string role) =>
            Json(await audit.ReadForRoleAsync(role, actor, null, default)).GetProperty("events").EnumerateArray().ToArray();
        string? Reference(JsonElement entry) => entry.GetProperty("reference").GetString();
        var filer = Assert.Single(await Events(RoleNames.Filer));
        Assert.Equal(ownCase.Reference, Reference(filer));
        Assert.Equal("Grievance submitted", filer.GetProperty("action").GetString());
        Assert.Equal(JsonValueKind.Null, filer.GetProperty("actorId").ValueKind);
        Assert.Equal("CGMS", filer.GetProperty("actorName").GetString());
        Assert.Empty(filer.GetProperty("changes").EnumerateArray());
        Assert.Equal(new[] { ownCase.Reference, ownCase.Reference }, (await Events(RoleNames.CaseOfficer)).Select(Reference));
        Assert.Equal(otherCase.Reference, Reference(Assert.Single(await Events(RoleNames.GrievanceReviewer))));
        Assert.Equal(assigned.Id.ToString(), Reference(Assert.Single(await Events(RoleNames.ComplianceOwner))));
        Assert.Equal(new[] { assigned.Id, colleague.Id, obligation.Id }.Select(id => id.ToString()).Order(),
            (await Events(RoleNames.ComplianceManager)).Select(Reference).Order());
        Assert.Equal("platform", Assert.Single(await Events(RoleNames.SuperAdmin)).GetProperty("workflow").GetString());
        Assert.DoesNotContain("Administrator invitation issued", Json(await audit.ReadAsync(null, null, null, default)).GetRawText());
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
    public async Task OfficerCannotProposeAfterWaitingForHandover()
    {
        await using var handover = fixture.NewScope();
        await using var officer = fixture.NewScope();
        var db = handover.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var writer = officer.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var dept = NewDepartment(db);
        var old = NewUser(db, dept.Id);
        var next = NewUser(db, dept.Id);
        var intake = NewUser(db, dept.Id);
        var item = new Grievance { Id = Guid.NewGuid(), FilerId = intake.Id, DepartmentId = dept.Id,
            Reference = $"GRV-{Guid.NewGuid():N}".ToUpperInvariant(), Subject = "Library", Description = "Test",
            Status = GrievanceStatus.Assigned };
        var previous = new GrievanceAssignment { GrievanceId = item.Id, AssignedById = intake.Id,
            AssigneeId = old.Id, Kind = GrievanceAssignmentKind.CaseOfficer };
        db.AddRange(item, previous);
        await db.SaveChangesAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        await writer.Database.OpenConnectionAsync(ct);
        var pid = ((NpgsqlConnection)writer.Database.GetDbConnection()).ProcessID;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Grievances.Where(g => g.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, item.Status), ct);
        var service = officer.ServiceProvider.GetRequiredService<GrievanceCaseService>();
        var pending = service.ProposeOutcomeAsync(ForDepartment(old, dept), item.Reference, new("Stale proposal"), ct);
        // Wait for PostgreSQL to confirm the officer's UPDATE is blocked, not a timing guess.
        while (!await db.Database.SqlQuery<bool>(
            $"SELECT pg_backend_pid() = ANY(pg_blocking_pids({pid})) AS \"Value\"").SingleAsync(ct))
            await Task.Delay(20, ct);
        previous.EndedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        db.Add(new GrievanceAssignment { GrievanceId = item.Id, AssignedById = intake.Id,
            AssigneeId = next.Id, Kind = GrievanceAssignmentKind.CaseOfficer });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        Assert.Equal(WorkflowOutcome.Conflict, (await pending).Outcome);
        await db.Entry(item).ReloadAsync(ct);
        Assert.Equal(GrievanceStatus.Assigned, item.Status);
        Assert.False(await db.GrievanceOutcomeProposals.AnyAsync(p => p.GrievanceId == item.Id, ct));
    }

    [Theory]
    [InlineData(GrievanceStatus.Assigned, false)]
    [InlineData(GrievanceStatus.Investigating, true)]
    public async Task IntakeRequiresConfirmationAndCanReplaceAnOfficer(GrievanceStatus status, bool removeGrant)
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var dept = NewDepartment(db);
        var actor = NewUser(db, dept.Id);
        var original = NewUser(db, dept.Id);
        var replacement = NewUser(db, dept.Id);
        var grantId = await GrantAsync(db, original, RoleNames.CaseOfficer, dept.Id);
        await GrantAsync(db, replacement, RoleNames.CaseOfficer, dept.Id);
        var category = new GrievanceCategory { Name = dept.Name, NormalizedName = dept.Name.ToUpperInvariant(), DepartmentId = dept.Id };
        var item = new Grievance { DepartmentId = dept.Id, FilerId = actor.Id, Status = GrievanceStatus.Acknowledged,
            Reference = $"GRV-{Guid.NewGuid():N}".ToUpperInvariant(), Subject = "Test", Description = "Library", Category = dept.Name };
        db.AddRange(category, item);
        await db.SaveChangesAsync();
        var intake = scope.ServiceProvider.GetRequiredService<GrievanceIntakeService>();
        var staff = ForDepartment(actor, dept);
        var reference = item.Reference;
        var initial = new GrievanceIntakeService.AssignRequest(original.Id, dept.Id);
        var blocked = await intake.AssignAsync(staff, reference, initial, default);
        Assert.Equal(WorkflowOutcome.Conflict, blocked.Outcome);
        Assert.Contains("category", blocked.Error);
        Assert.Equal(WorkflowOutcome.Succeeded, (await intake.CategorizeAsync(staff, reference,
            new(dept.Name, dept.Id, dept.Id, dept.Name), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await intake.AssignAsync(staff, reference, initial, default)).Outcome);
        await db.Entry(item).ReloadAsync();
        item.Status = status;
        var admin = scope.ServiceProvider.GetRequiredService<AdministrationService>();
        var directory = Json(await admin.GetUser(original.Id, default));
        Assert.Equal(1, directory.GetProperty("openCases").GetInt32());
        if (removeGrant)
            Assert.Equal(WorkflowOutcome.Succeeded, (await admin.RevokeRoleAsync(staff, original.Id, new(grantId, dept.Id), default)).Outcome);
        else
            Assert.Equal(WorkflowOutcome.Succeeded, (await admin.SetStaffActiveAsync(staff, original.Id, new(false), default)).Outcome);
        var detail = Json(await intake.GetCaseAsync(staff, reference, default));
        var assignmentId = detail.GetProperty("assignmentId").GetGuid();
        var change = new GrievanceIntakeService.AssignRequest(replacement.Id, dept.Id, assignmentId);
        Assert.Equal(WorkflowOutcome.Succeeded, (await intake.AssignAsync(staff, reference, change, default)).Outcome);
        Assert.Equal(WorkflowOutcome.Conflict, (await intake.AssignAsync(staff, reference, change, default)).Outcome);
        var history = await db.GrievanceAssignments.AsNoTracking().Where(a => a.GrievanceId == item.Id).ToArrayAsync();
        Assert.Equal(2, history.Length);
        Assert.Equal(replacement.Id, Assert.Single(history, a => a.EndedAt == null).AssigneeId);
        Assert.True(await db.WorkflowAuditEvents.AnyAsync(e => e.Reference == reference && e.Action == "Case officer reassigned"));
        await db.Entry(item).ReloadAsync();
        Assert.Equal(status, item.Status);
    }

    [Fact]
    public async Task DormantAuditorCannotBeGrantedAndOrdinaryGrantsAreAudited()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var department = NewDepartment(db);
        var actor = ForDepartment(NewUser(db, department.Id), department);
        var staff = NewUser(db, department.Id);
        await db.SaveChangesAsync();
        var admin = scope.ServiceProvider.GetRequiredService<AdministrationService>();
        var auditor = await db.Roles.SingleAsync(r => r.Name == RoleNames.Auditor);
        var owner = await db.Roles.SingleAsync(r => r.Name == RoleNames.ComplianceOwner);
        Assert.DoesNotContain(auditor.Name, Json(await admin.GetRoles(default)).GetRawText());
        Assert.Equal(WorkflowOutcome.Denied, (await admin.AssignRoleAsync(actor, staff.Id, new(auditor.Id, department.Id), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Missing, (await admin.RevokeRoleAsync(actor, staff.Id, new(owner.Id, department.Id), default)).Outcome);
        Assert.Equal(WorkflowOutcome.Succeeded, (await admin.AssignRoleAsync(actor, staff.Id, new(owner.Id, department.Id), default)).Outcome);
        Assert.True(await db.WorkflowAuditEvents.AnyAsync(e => e.ActorId == actor.UserId &&
            e.Reference == staff.Id.ToString() && e.Action == "Staff role granted"));
    }

    [Fact]
    public async Task RosterEditsRevokeAccessAndRemovalRetainsHistory()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var department = NewDepartment(db);
        var row = new StudentRosterEntry { Id = Guid.NewGuid(), DisplayName = "Original", StudentNumber = "0009",
            Email = "student@example.test", NormalizedEmail = "STUDENT@EXAMPLE.TEST", DepartmentId = department.Id,
            Faculty = "BIT", SessionId = Guid.NewGuid(), CodeHash = "pending" };
        db.Add(row);
        db.Add(new Grievance { StudentRosterEntryId = row.Id, Subject = "Library", Description = "Record",
            Reference = $"GRV-{Guid.NewGuid():N}".ToUpperInvariant(), DepartmentId = department.Id });
        await db.SaveChangesAsync();
        var actor = ForDepartment(NewUser(db, department.Id), department);
        await db.SaveChangesAsync();
        var roster = scope.ServiceProvider.GetRequiredService<StudentRosterService>();
        var sessionId = row.SessionId;
        Assert.Equal(WorkflowOutcome.Succeeded, (await roster.ChangeAsync(actor, row.Id,
            new("0009", "Original", "student@example.test", "bit"), default)).Outcome);
        Assert.Equal(sessionId, row.SessionId);
        Assert.Equal("pending", row.CodeHash);
        Assert.Equal(WorkflowOutcome.Succeeded, (await roster.ChangeAsync(actor, row.Id,
            new("0009", "Updated", "changed@example.test", "BIT"), default)).Outcome);
        Assert.Null(row.SessionId);
        Assert.Null(row.CodeHash);
        Assert.Equal("Updated", row.DisplayName);
        Assert.Equal(WorkflowOutcome.Succeeded, (await roster.ChangeAsync(actor, row.Id, null, default)).Outcome);
        var events = await db.WorkflowAuditEvents.Where(e => e.ActorId == actor.UserId &&
            e.Workflow == "administration" && e.Reference == row.Id.ToString()).ToListAsync();
        var edit = Assert.Single(events, e => e.Action == "Student roster entry edited");
        using var changes = JsonDocument.Parse(edit.Changes);
        Assert.Collection(changes.RootElement.EnumerateArray(),
            name => Assert.Equal("Name", name.GetProperty("field").GetString()),
            email =>
            {
                Assert.Equal("Email", email.GetProperty("field").GetString());
                Assert.Equal("student@example.test", email.GetProperty("previousValue").GetString());
                Assert.Equal("changed@example.test", email.GetProperty("newValue").GetString());
            });
        Assert.Single(events, e => e.Action == "Student archived");
        Assert.DoesNotContain("0009", Json(await roster.ListAsync(default)).GetRawText());
        Assert.True(await db.Grievances.AnyAsync(g => g.StudentRosterEntryId == row.Id));
        Assert.Contains("0009", Json(await roster.ListAsync(default, true)).GetRawText());
        Assert.Equal(WorkflowOutcome.Succeeded, (await roster.RestoreAsync(actor, row.Id, default)).Outcome);
        Assert.Null(row.SessionId);
        Assert.Null(row.CodeHash);
        Assert.True(await db.WorkflowAuditEvents.AnyAsync(e => e.Action == "Student restored" && e.Reference == row.Id.ToString()));
        Assert.Equal(WorkflowOutcome.Missing, (await roster.RestoreAsync(actor, row.Id, default)).Outcome);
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
