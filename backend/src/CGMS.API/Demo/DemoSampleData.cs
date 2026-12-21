using System.Text;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Demo;

internal static class DemoSampleData
{
    internal static async Task AddAsync(CgmsDbContext db, Func<DemoWorkspace.DemoAccount, string> passwordHash, CancellationToken token)
    {
        var now = DateTimeOffset.UtcNow;
        var library = new Department { Id = Guid.NewGuid(), Name = "Library",
            EscalationContactName = "Library Help Desk", EscalationContactEmail = "library.help@gm.test" };
        var affairs = new Department { Id = Guid.NewGuid(), Name = "Student Affairs" };
        var technology = new Department { Id = Guid.NewGuid(), Name = "Information Technology" };
        db.AddRange(library, affairs, technology);
        foreach (var (category, department) in new[] { ("Library services", library), ("Campus services", affairs), ("Student portal access", technology) })
            db.Add(new GrievanceCategory { Name = category, NormalizedName = GrievanceCategory.NormalizeName(category),
                DepartmentId = department.Id });

        var roles = await db.Roles.ToDictionaryAsync(role => role.Name, token);
        var users = new Dictionary<string, User>();
        foreach (var account in DemoWorkspace.Accounts)
        {
            if (account.Role == RoleNames.SuperAdmin)
            {
                db.Add(new SuperAdminAccount { Email = account.Email, NormalizedEmail = account.Email.ToUpperInvariant(),
                    DisplayName = "Demo Super Admin", PasswordHash = passwordHash(account) });
                continue;
            }
            var user = new User { Id = Guid.NewGuid(), Email = account.Email, NormalizedEmail = account.Email.ToUpperInvariant(),
                DisplayName = $"Demo {account.Label}", PasswordHash = passwordHash(account),
                DepartmentId = account.Role == RoleNames.SystemAdministrator ? null : library.Id };
            db.Add(user);
            db.Add(new UserRole { UserId = user.Id, RoleId = roles[account.Role].Id });
            users.Add(account.Role, user);
        }

        var student = new StudentRosterEntry { Id = Guid.NewGuid(), StudentNumber = DemoWorkspace.StudentId,
            DisplayName = "Asha Library Sample", Email = DemoWorkspace.StudentEmail,
            NormalizedEmail = DemoWorkspace.StudentEmail.ToUpperInvariant(), Faculty = "BCA-IT", DepartmentId = library.Id };
        db.Add(student);
        db.Add(new StaffInvitation { Email = "library.assistant.demo@gm.test",
            NormalizedEmail = "LIBRARY.ASSISTANT.DEMO@GM.TEST", DepartmentId = library.Id, ExpiresAt = now.AddDays(-1) });

        AddGrievances(db, library, student, users, now);
        AddCompliance(db, library, users, now);
    }

    private static void AddGrievances(CgmsDbContext db, Department library, StudentRosterEntry student,
        Dictionary<string, User> users, DateTimeOffset now)
    {
        var filer = users[RoleNames.Filer];
        var officer = users[RoleNames.CaseOfficer];
        var reviewer = users[RoleNames.GrievanceReviewer];
        var intake = users[RoleNames.GrievanceIntakeOfficer];
        var examples = new (string Subject, string Description, GrievanceStatus Status, bool Student)[]
        {
            ("Book still shown as borrowed", "A returned book is still on the borrowing record.", GrievanceStatus.Submitted, true),
            ("Library study room access", "The room remained locked during its advertised opening hours.", GrievanceStatus.Acknowledged, false),
            ("Catalogue printout missing", "A printed catalogue entry could not be found at the help desk.", GrievanceStatus.Investigating, false),
            ("Incorrect late return notice", "A return receipt shows the book was returned on time.", GrievanceStatus.AwaitingReview, false),
            ("Incorrect library membership date", "The membership record shows the wrong start date.", GrievanceStatus.Resolved, true),
            ("Missing shelf signs", "The signs near the reference shelves were missing.", GrievanceStatus.Closed, true)
        };
        for (var index = 0; index < examples.Length; index++)
        {
            var row = examples[index];
            var item = new Grievance { Id = Guid.NewGuid(), Reference = $"GRV-DEMO-{index + 1:000}",
                Subject = row.Subject, Description = row.Description, Category = "Library services", DepartmentId = library.Id,
                StudentRosterEntryId = row.Student ? student.Id : null, FilerId = row.Student ? null : filer.Id,
                Status = row.Status, SubmittedAt = now.AddDays(-index - 2),
                ClosedAt = row.Status == GrievanceStatus.Closed ? now.AddDays(-1) : null };
            db.Add(item);
            Audit(db, row.Student ? student.Id : filer.Id, row.Student ? student.DisplayName : filer.DisplayName,
                "grievance", "Case", item.Reference, "Grievance submitted", item.SubmittedAt);

            if (item.Status < GrievanceStatus.Investigating) continue;
            db.Add(new GrievanceAssignment { GrievanceId = item.Id, AssigneeId = officer.Id, AssignedById = intake.Id,
                Kind = GrievanceAssignmentKind.CaseOfficer, AssignedAt = item.SubmittedAt.AddHours(2), EndedAt = item.ClosedAt });
            db.Add(new GrievanceInvestigationNote { GrievanceId = item.Id, AuthorId = officer.Id,
                Text = "Checked the supporting records with the Library help desk.", CreatedAt = item.SubmittedAt.AddDays(1) });
            Audit(db, officer.Id, officer.DisplayName, "grievance", "Case", item.Reference, "Investigation note added",
                item.SubmittedAt.AddDays(1));

            if (item.Status < GrievanceStatus.AwaitingReview) continue;
            var proposal = new GrievanceOutcomeProposal { Id = Guid.NewGuid(), GrievanceId = item.Id,
                ProposedById = officer.Id, SubmittedAt = item.SubmittedAt.AddDays(2),
                Text = "Correct the library record and confirm the update to the filer." };
            db.Add(proposal);
            Audit(db, officer.Id, officer.DisplayName, "grievance", "Case", item.Reference, "Outcome proposed", proposal.SubmittedAt);
            if (item.Status < GrievanceStatus.Resolved) continue;
            var review = new GrievanceOutcomeReview { Id = Guid.NewGuid(), ProposalId = proposal.Id, ReviewerId = reviewer.Id,
                Approved = true, ReviewedAt = proposal.SubmittedAt.AddHours(2), Feedback = "Verified against the library record." };
            db.Add(review);
            Audit(db, reviewer.Id, reviewer.DisplayName, "grievance", "Case", item.Reference, "Outcome approved", review.ReviewedAt);
            if (item.Status != GrievanceStatus.Closed) continue;
            db.Add(new GrievanceOutcomePublication { GrievanceId = item.Id, ReviewId = review.Id, SharedById = reviewer.Id,
                ClosedById = reviewer.Id, SharedAt = review.ReviewedAt.AddHours(1),
                Message = "The reference shelf signs have been replaced. Thank you for reporting this." });
            Audit(db, reviewer.Id, reviewer.DisplayName, "grievance", "Case", item.Reference, "Case closed", item.ClosedAt!.Value);
        }
    }

    private static void AddCompliance(CgmsDbContext db, Department library, Dictionary<string, User> users, DateTimeOffset now)
    {
        var owner = users[RoleNames.ComplianceOwner];
        var manager = users[RoleNames.ComplianceManager];
        var examples = new (string Title, ComplianceTaskStatus Status, int DueInDays)[]
        {
            ("Check accessible reading desks", ComplianceTaskStatus.Assigned, 5),
            ("Verify emergency exit signs", ComplianceTaskStatus.InProgress, -2),
            ("Review library loan records", ComplianceTaskStatus.AwaitingReview, 3),
            ("Confirm inventory checklist", ComplianceTaskStatus.Completed, -1)
        };
        foreach (var row in examples)
        {
            var obligation = new ComplianceObligation { Id = Guid.NewGuid(), DepartmentId = library.Id, Title = row.Title,
                Description = "Complete the check and attach the library checklist as evidence.", SourceReference = "College operations checklist" };
            var task = new ComplianceTask { Id = Guid.NewGuid(), ObligationId = obligation.Id, OwnerId = owner.Id,
                DueDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(row.DueInDays), Status = row.Status,
                ProgressNote = row.Status == ComplianceTaskStatus.Assigned ? null : "The library team has started the checklist.",
                CompletedAt = row.Status == ComplianceTaskStatus.Completed ? now.AddDays(-1) : null };
            db.AddRange(obligation, task);
            Audit(db, manager.Id, manager.DisplayName, "compliance", "Obligation", obligation.Id.ToString(), "Obligation created", now.AddDays(-5));
            Audit(db, manager.Id, manager.DisplayName, "compliance", "Task", task.Id.ToString(), "Task assigned", now.AddDays(-4));
            if (row.Status is not (ComplianceTaskStatus.AwaitingReview or ComplianceTaskStatus.Completed)) continue;
            var evidence = new ComplianceEvidence { Id = Guid.NewGuid(), TaskId = task.Id, SubmittedById = owner.Id,
                FileName = "library-checklist.txt", Content = Encoding.UTF8.GetBytes("Sample library checklist completed."),
                Note = "Checked against the library log.", SubmittedAt = now.AddDays(-2) };
            db.Add(evidence);
            Audit(db, owner.Id, owner.DisplayName, "compliance", "Task", task.Id.ToString(), "Evidence submitted", evidence.SubmittedAt);
            if (row.Status != ComplianceTaskStatus.Completed) continue;
            db.Add(new ComplianceReview { EvidenceId = evidence.Id, ReviewerId = manager.Id, Decision = ComplianceReviewDecision.Approved,
                Note = "Checklist accepted.", ReviewedAt = task.CompletedAt!.Value });
            Audit(db, manager.Id, manager.DisplayName, "compliance", "Task", task.Id.ToString(), "Task approved", task.CompletedAt.Value);
        }
    }

    private static void Audit(CgmsDbContext db, Guid actorId, string actorName, string workflow, string target, string reference,
        string action, DateTimeOffset occurredAt) => db.Add(new WorkflowAuditEvent
        {
            ActorId = actorId, ActorName = actorName, Workflow = workflow, TargetType = target,
            Reference = reference, Action = action, OccurredAt = occurredAt, Changes = "[]"
        });
}
