using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CGMS.API.Controllers;
using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CGMS.Tests;

public sealed class HttpReviewTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IDisposable
{
    private const string Student = "/api/student-grievances";
    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly TestClock clock = new();
    private readonly Inbox inbox = new();
    private readonly InvitationInbox invitations = new();
    private WebApplicationFactory<AuthController>? host;

    // Only installed inside TestServer. Production never trusts a caller-supplied test address.
    private sealed class TestAddress : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Address"].ToString(), out var address))
                    context.Connection.RemoteIpAddress = address;
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Test-Effective-Address"] = context.Connection.RemoteIpAddress?.ToString();
                    context.Response.Headers["X-Test-Effective-Scheme"] = context.Request.Scheme;
                    return Task.CompletedTask;
                });
                await proceed();
            });
            next(app);
        };
    }

    private HttpClient Client(bool cookies = true)
    {
        host ??= new WebApplicationFactory<AuthController>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Cgms", fixture.ConnectionString);
            builder.UseSetting("StudentGrievances:Enabled", "true");
            builder.UseSetting("ReverseProxy:KnownProxies:0", "192.0.2.10");
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, TestAddress>().AddSingleton<IStudentVerificationMailer>(inbox).AddSingleton<TimeProvider>(clock));
            builder.ConfigureServices(services => services.AddSingleton<IStaffInvitationMailer>(invitations));
        });
        return host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = cookies });
    }

    public void Dispose() => host?.Dispose();

    private sealed class Inbox : IStudentVerificationMailer
    {
        public bool IsEnabled => true;
        public List<string> Codes { get; } = [];
        public Task SendCodeAsync(string email, string code, CancellationToken cancellationToken)
        {
            Codes.Add(code);
            return Task.CompletedTask;
        }
    }

    private sealed class InvitationInbox : IStaffInvitationMailer
    {
        public bool IsEnabled => true;
        public List<string> Tokens { get; } = [];
        public Task<bool> SendAsync(string email, string token, CancellationToken cancellationToken)
        {
            Tokens.Add(token);
            return Task.FromResult(true);
        }
    }

    private async Task<(string Email, string Password, Guid RoleId)> SeedStaff(string role, Guid? departmentId = null)
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var email = Guid.NewGuid().ToString("N") + "@example.test";
        var password = Guid.NewGuid().ToString();
        var user = new User { Id = Guid.NewGuid(), DisplayName = "Test staff", Email = email,
            NormalizedEmail = email.ToUpperInvariant(), PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHashService>().Hash(password) };
        var roleId = db.Roles.Single(item => item.Name == role).Id;
        db.Add(user);
        db.Add(new UserRole { UserId = user.Id, RoleId = roleId, DepartmentId = departmentId });
        await db.SaveChangesAsync();
        return (email, password, roleId);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string url, object data, string api = "/api")
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>(api + "/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(data) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task OrganizationAdministratorsAndTheirRecordsStayInTheirOwnDatabases()
    {
        using var client = Client();
        using var admin = Client();
        await using var scope = fixture.NewScope();
        var database = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var platformEmail = "platform-" + Guid.NewGuid().ToString("N") + "@example.test";
        const string platformPassword = "Platform-password-for-test";
        database.SuperAdminAccounts.Add(new SuperAdminAccount
        {
            Id = Guid.NewGuid(), DisplayName = "Platform test administrator", Email = platformEmail,
            NormalizedEmail = platformEmail.ToUpperInvariant(),
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHashService>().Hash(platformPassword)
        });
        await database.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await Post(client, "/api/auth/sign-in", new
            { email = platformEmail, password = platformPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/org")).StatusCode);
        const string adminEmail = "shared-address@example.test";
        const string firstPassword = "First-organization-password";
        const string secondPassword = "Second-organization-password";
        foreach (var (slug, password) in new[] { ("test-first", firstPassword), ("test-second", secondPassword) })
        {
            var api = "/api/org/" + slug;
            Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/super-admin/organizations", new { name = slug, slug })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(api + "/auth/me")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Post(client, $"/api/super-admin/organizations/{slug}/administrator-invitation",
                new { email = adminEmail })).StatusCode);
            var token = invitations.Tokens.Last();
            var other = slug == "test-first" ? "/api/org/test-second" : "/api/org/test-first";
            Assert.Equal(slug == "test-first" ? HttpStatusCode.NotFound : HttpStatusCode.BadRequest,
                (await Post(admin, other + "/auth/staff-invitations/accept",
                    new { token, password, displayName = slug }, slug == "test-first" ? "/api" : other)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Post(admin, api + "/auth/staff-invitations/accept",
                new { token, password, displayName = slug }, api)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, api + "/auth/sign-in",
                new { email = adminEmail, password }, api)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/admin/departments")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(api + "/super-admin/organizations")).StatusCode);
        }

        const string first = "/api/org/test-first";
        const string second = "/api/org/test-second";
        Assert.Equal(HttpStatusCode.Created, (await Post(admin, first + "/admin/departments",
            new { name = "First org department" }, first)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(admin, second + "/admin/departments",
            new { name = "Second org department" }, second)).StatusCode);
        var firstDepartments = await admin.GetFromJsonAsync<JsonElement>(first + "/admin/departments");
        var secondDepartments = await admin.GetFromJsonAsync<JsonElement>(second + "/admin/departments");
        Assert.Equal("First org department", Assert.Single(firstDepartments.EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Second org department", Assert.Single(secondDepartments.EnumerateArray()).GetProperty("name").GetString());
        Assert.False(await database.Users.AnyAsync(item => item.Email == adminEmail));
        var organizations = await database.Organizations.AsNoTracking().ToArrayAsync();
        Assert.Equal(2, organizations.Select(item => item.DatabaseName).Distinct().Count());
        using var foreign = Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(foreign, second + "/auth/sign-in",
            new { email = adminEmail, password = firstPassword }, second)).StatusCode);
    }

    private async Task<StudentRosterEntry> SeedStudent()
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var id = Guid.NewGuid().ToString("N");
        var department = new Department { Id = Guid.NewGuid(), Name = id };
        var row = new StudentRosterEntry { Id = Guid.NewGuid(), StudentNumber = id, DepartmentId = department.Id,
            DisplayName = "Test student", Email = id + "@example.test", NormalizedEmail = (id + "@example.test").ToUpperInvariant() };
        db.AddRange(department, row);
        await db.SaveChangesAsync();
        return row;
    }

    [Fact]
    public async Task WriteWithoutCsrfIsRejected()
    {
        using var client = Client();
        var result = await client.PostAsJsonAsync(Student + "/request-code", new { studentId = "0042" });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Empty(inbox.Codes);
    }

    [Fact]
    public async Task ForwardedClientInformationRequiresAConfiguredProxy()
    {
        using var client = Client();
        foreach (var (peer, expectedAddress, expectedScheme) in new[]
        {
            ("192.0.2.10", "198.51.100.20", "https"),
            ("192.0.2.11", "192.0.2.11", "http")
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost" + Student + "/session");
            request.Headers.Add("X-Test-Address", peer);
            request.Headers.Add("X-Forwarded-For", "198.51.100.20");
            request.Headers.Add("X-Forwarded-Proto", "https");
            using var response = await client.SendAsync(request);
            Assert.Equal(expectedAddress, Assert.Single(response.Headers.GetValues("X-Test-Effective-Address")));
            Assert.Equal(expectedScheme, Assert.Single(response.Headers.GetValues("X-Test-Effective-Scheme")));
        }
    }

    [Fact]
    public async Task FiveFailuresBlockOnlyThatSourceForTheCurrentCode()
    {
        using var client = Client();
        var studentId = (await SeedStudent()).StudentNumber;
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        var correct = Assert.Single(inbox.Codes);
        var wrong = correct == "000000" ? "111111" : "000000";
        for (int i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, Student + "/verify-code", new { studentId, code = wrong })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, Student + "/verify-code", new { studentId, code = correct })).StatusCode);
        using var other = Client();
        other.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.9");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(other, Student + "/verify-code", new { studentId, code = correct })).StatusCode);
    }

    [Fact]
    public async Task VerificationBudgetIsSharedAcrossSourcesAndResetsWhenCodeIsReissued()
    {
        using var first = Client();
        using var second = Client();
        using var student = Client();
        first.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.5");
        second.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.6");
        student.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.7");
        var studentId = (await SeedStudent()).StudentNumber;
        (await Post(student, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        var correct = Assert.Single(inbox.Codes);
        var wrong = correct == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++)
        {
            var responses = await Task.WhenAll(
                Post(first, Student + "/verify-code", new { studentId, code = wrong }),
                Post(second, Student + "/verify-code", new { studentId, code = wrong }));
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        }

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Post(student, Student + "/verify-code", new { studentId, code = correct })).StatusCode);
        clock.Now = clock.Now.AddSeconds(61);
        (await Post(student, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        Assert.Equal(2, inbox.Codes.Count);
        Assert.Equal(HttpStatusCode.NoContent,
            (await Post(student, Student + "/verify-code", new { studentId, code = inbox.Codes[1] })).StatusCode);
    }

    [Fact]
    public async Task CooldownAndRateLimitDoNotBlockAnotherStudent()
    {
        using var client = Client();
        var studentId = (await SeedStudent()).StudentNumber;
        for (int i = 0; i < 8; i++)
        {
            var response = await Post(client, Student + "/request-code", new { studentId });
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Contains(i == 0 ? "minute" : "recently", await response.Content.ReadAsStringAsync());
        }
        Assert.Single(inbox.Codes);
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        Assert.Single(inbox.Codes);
        (await Post(client, Student + "/request-code", new { studentId = (await SeedStudent()).StudentNumber })).EnsureSuccessStatusCode();
        Assert.Equal(2, inbox.Codes.Count);
    }

    [Fact]
    public async Task ExhaustedSendAllowanceDoesNotBlockAnotherAddress()
    {
        using var first = Client();
        using var second = Client();
        first.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.5");
        second.DefaultRequestHeaders.Add("X-Test-Address", "192.0.2.6");
        var studentId = (await SeedStudent()).StudentNumber;
        for (var i = 0; i < 8; i++)
        {
            (await Post(first, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
            clock.Now = clock.Now.AddSeconds(61);
        }
        Assert.Equal(8, inbox.Codes.Count);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Post(first, Student + "/request-code", new { studentId })).StatusCode);
        (await Post(second, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        Assert.Equal(9, inbox.Codes.Count);
    }

    private async Task<string> SeedCase(StudentRosterEntry owner)
    {
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var reference = $"GRV-{Guid.NewGuid():N}".ToUpperInvariant();
        db.Add(new Grievance { DepartmentId = owner.DepartmentId, StudentRosterEntryId = owner.Id,
            Reference = reference, Subject = "Library", Description = "Test complaint" });
        await db.SaveChangesAsync();
        return reference;
    }

    [Fact]
    public async Task StudentsCanReadOnlyTheirOwnCasesAndLogoutRevokesPriorTicket()
    {
        using var client = Client();
        var row = await SeedStudent();
        var mine = await SeedCase(row);
        var other = await SeedCase(await SeedStudent());
        var studentId = row.StudentNumber;
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        var verified = await Post(client, Student + "/verify-code", new { studentId, code = Assert.Single(inbox.Codes) });
        verified.EnsureSuccessStatusCode();
        using var prior = Client(false);
        prior.DefaultRequestHeaders.Add("Cookie", verified.Headers.GetValues("Set-Cookie")
            .Single(v => v.StartsWith("CGMS.StudentVerification=")).Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await prior.GetAsync(Student + "/session")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Student + "/" + mine)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Student + "/" + other)).StatusCode);
        (await Post(client, Student + "/sign-out", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await prior.GetAsync(Student + "/session")).StatusCode);
    }

    [Fact]
    public async Task StudentsCanSelectOtherDepartmentsAndMappedCategoriesStillRoute()
    {
        using var client = Client();
        var student = await SeedStudent();
        var destination = await SeedStudent();
        var category = "Facilities " + Guid.NewGuid().ToString("N");
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        db.GrievanceCategories.Add(new GrievanceCategory { Name = category,
            NormalizedName = GrievanceCategory.NormalizeName(category), DepartmentId = destination.DepartmentId });
        await db.SaveChangesAsync();
        (await Post(client, Student + "/request-code", new { studentId = student.StudentNumber })).EnsureSuccessStatusCode();
        (await Post(client, Student + "/verify-code", new { studentId = student.StudentNumber, code = Assert.Single(inbox.Codes) }))
            .EnsureSuccessStatusCode();
        var portal = await client.GetFromJsonAsync<JsonElement>(Student);
        Assert.Contains(portal.GetProperty("departments").EnumerateArray(),
            department => department.GetProperty("id").GetGuid() == destination.DepartmentId);

        var manual = await Post(client, Student, new { submissionId = Guid.NewGuid(), subject = "Washroom cleaning",
            description = "Please clean the washroom.", departmentId = destination.DepartmentId });
        Assert.Equal(HttpStatusCode.Created, manual.StatusCode);
        var mapped = await Post(client, Student, new { submissionId = Guid.NewGuid(), subject = "Mapped grievance",
            description = "Please check the facilities.", category, departmentId = student.DepartmentId });
        Assert.Equal(HttpStatusCode.Created, mapped.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, Student, new { submissionId = Guid.NewGuid(),
            subject = "Invalid department", description = "Test invalid destination.", departmentId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(new[] { destination.DepartmentId, destination.DepartmentId }, await db.Grievances
            .Where(grievance => grievance.StudentRosterEntryId == student.Id).Select(grievance => grievance.DepartmentId!.Value)
            .ToArrayAsync());
    }

    [Fact]
    public async Task IdleBrowserCanStillRevokeAnIndependentlyActiveCopy()
    {
        using var client = Client();
        var studentId = (await SeedStudent()).StudentNumber;
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        var verified = await Post(client, Student + "/verify-code", new { studentId, code = Assert.Single(inbox.Codes) });
        var cookie = verified.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("CGMS.StudentVerification="));
        Assert.Contains("max-age=3600", cookie);
        using var copy = Client(false);
        copy.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        clock.Now = clock.Now.AddMinutes(4);
        Assert.Equal(HttpStatusCode.OK, (await copy.GetAsync(Student)).StatusCode);
        clock.Now = clock.Now.AddMinutes(4);
        Assert.Equal(HttpStatusCode.OK, (await copy.GetAsync(Student)).StatusCode);
        (await Post(client, Student + "/sign-out", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await copy.GetAsync(Student + "/session")).StatusCode);
    }

    [Fact]
    public async Task PassiveChecksDoNotRenewAnIdleSession()
    {
        using var client = Client();
        var studentId = (await SeedStudent()).StudentNumber;
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        (await Post(client, Student + "/verify-code", new { studentId, code = Assert.Single(inbox.Codes) })).EnsureSuccessStatusCode();
        clock.Now = clock.Now.AddMinutes(4);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Student + "/session")).StatusCode);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, Student + "/activity", new { })).StatusCode);
    }

    [Fact]
    public async Task ActivityCannotExtendTheAbsoluteStudentDeadline()
    {
        using var client = Client();
        var studentId = (await SeedStudent()).StudentNumber;
        (await Post(client, Student + "/request-code", new { studentId })).EnsureSuccessStatusCode();
        (await Post(client, Student + "/verify-code", new { studentId, code = Assert.Single(inbox.Codes) })).EnsureSuccessStatusCode();
        for (int i = 0; i < 14; i++)
        {
            clock.Now = clock.Now.AddMinutes(4);
            (await Post(client, Student + "/activity", new { })).EnsureSuccessStatusCode();
        }
        clock.Now = clock.Now.AddMinutes(3);
        (await Post(client, Student + "/activity", new { })).EnsureSuccessStatusCode();
        clock.Now = clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Student + "/session")).StatusCode);
    }

    [Fact]
    public async Task IntakeCanCancelWithReasonAndReadOnlyScopedHistory()
    {
        var student = await SeedStudent();
        var mine = await SeedCase(student);
        var other = await SeedCase(await SeedStudent());
        using var client = Client();
        await using (var scope = fixture.NewScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
            db.Add(new WorkflowAuditEvent { Workflow = "grievance", TargetType = "Case", Reference = other,
                Action = "Outside department", ActorName = "Test staff", Changes = "[]" });
            await db.SaveChangesAsync();
        }
        var officer = await SeedStaff(RoleNames.GrievanceIntakeOfficer, student.DepartmentId);
        (await Post(client, "/api/auth/sign-in", new { officer.Email, officer.Password })).EnsureSuccessStatusCode();
        var ownCase = "/api/grievance-intake/" + mine;
        var otherCase = "/api/grievance-intake/" + other;
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(otherCase + "/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(client, otherCase + "/cancel", new { reason = "Duplicate." })).StatusCode);
        (await Post(client, ownCase + "/acknowledge", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, ownCase + "/cancel", new { reason = "   " })).StatusCode);
        (await Post(client, ownCase + "/cancel", new { reason = "Duplicate of an existing case." })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Post(client, ownCase + "/cancel", new { reason = "Repeated." })).StatusCode);
        var detail = await client.GetFromJsonAsync<JsonElement>(ownCase);
        Assert.Equal("Cancelled", detail.GetProperty("case").GetProperty("status").GetString());
        Assert.Equal("Duplicate of an existing case.", detail.GetProperty("cancellationReason").GetString());
        Assert.False(detail.GetProperty("canCancel").GetBoolean());
        var entries = (await client.GetFromJsonAsync<JsonElement>(ownCase + "/history")).GetProperty("events").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Grievance cancelled", "Grievance acknowledged" }, entries.Select(item => item.GetProperty("action").GetString()));
        var auditLog = await client.GetFromJsonAsync<JsonElement>("/api/grievance-intake/audit-log");
        Assert.Equal(new[] { mine, mine },
            auditLog.GetProperty("events").EnumerateArray().Select(item => item.GetProperty("reference").GetString()));
    }

    [Fact]
    public async Task StaffSignInsAndSignOutAreIndependentWithinOneCookieJar()
    {
        using var client = Client();
        var first = await SeedStaff(RoleNames.GrievanceIntakeOfficer);
        var second = await SeedStaff(RoleNames.GrievanceReviewer);
        var tabA = Guid.NewGuid().ToString("N");
        var tabB = Guid.NewGuid().ToString("N");
        void SelectTab(string id)
        {
            client.DefaultRequestHeaders.Remove("X-CGMS-Tab");
            client.DefaultRequestHeaders.Add("X-CGMS-Tab", id);
        }
        SelectTab(tabA);
        (await Post(client, "/api/auth/sign-in", new { first.Email, first.Password })).EnsureSuccessStatusCode();
        SelectTab(tabB);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        (await Post(client, "/api/auth/sign-in", new { second.Email, second.Password })).EnsureSuccessStatusCode();
        Assert.Equal(second.Email, (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString());
        SelectTab(tabA);
        Assert.Equal(first.Email, (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString());
        (await Post(client, "/api/auth/sign-out", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        SelectTab(tabB);
        Assert.Equal(second.Email, (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString());
    }

    [Fact]
    public async Task InvitationAssignsOnlySelectedStaffRoleAndDepartmentAtAcceptance()
    {
        using var admin = Client();
        using var employee = Client();
        var departmentId = (await SeedStudent()).DepartmentId;
        var administrator = await SeedStaff(RoleNames.SystemAdministrator);
        var owner = await SeedStaff(RoleNames.ComplianceOwner);
        (await Post(admin, "/api/auth/sign-in", new { administrator.Email, administrator.Password })).EnsureSuccessStatusCode();

        const string invite = "/api/admin/staff-invitations";
        var email = $"{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(admin, invite, new { email, departmentId, administrator.RoleId })).StatusCode);
        Assert.Empty(invitations.Tokens);
        (await Post(admin, invite, new { email, departmentId, owner.RoleId })).EnsureSuccessStatusCode();
        (await Post(admin, invite, new { email, departmentId, owner.RoleId })).EnsureSuccessStatusCode();
        var acceptance = "/api/auth/staff-invitations/accept";
        var password = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(employee, acceptance,
            new { token = invitations.Tokens[0], displayName = "New employee", password })).StatusCode);
        (await Post(employee, acceptance, new { token = invitations.Tokens[1], displayName = "New employee", password })).EnsureSuccessStatusCode();
        (await Post(employee, "/api/auth/sign-in", new { email, password })).EnsureSuccessStatusCode();
        var account = await employee.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var grant = Assert.Single(account.GetProperty("roles").EnumerateArray());
        Assert.Equal(RoleNames.ComplianceOwner, grant.GetProperty("role").GetString());
        Assert.Equal(departmentId, grant.GetProperty("departmentId").GetGuid());

        var settings = await admin.GetFromJsonAsync<JsonElement>("/api/admin/workflow-deadlines");
        Assert.Contains(settings.GetProperty("timeZones").EnumerateArray(), zone => zone.GetString() == "Asia/Kathmandu");
    }
}
