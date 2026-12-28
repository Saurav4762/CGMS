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

    private static async Task<HttpResponseMessage> Post(HttpClient client, string url, object data)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(data) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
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
    public async Task IntakeCannotReadOutsideGrantedDepartment()
    {
        var student = await SeedStudent();
        var mine = await SeedCase(student);
        var other = await SeedCase(await SeedStudent());
        using var client = Client();
        await using var scope = fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var email = Guid.NewGuid().ToString("N") + "@example.test";
        var password = Guid.NewGuid().ToString();
        var user = new User { Id = Guid.NewGuid(), DisplayName = "Test staff", Email = email,
            NormalizedEmail = email.ToUpperInvariant(), PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHashService>().Hash(password) };
        db.Add(user);
        db.Add(new UserRole { UserId = user.Id, RoleId = db.Roles.Single(r => r.Name == RoleNames.GrievanceIntakeOfficer).Id,
            DepartmentId = student.DepartmentId });
        await db.SaveChangesAsync();
        (await Post(client, "/api/auth/sign-in", new { email, password })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/grievance-intake/" + mine)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/grievance-intake/" + other)).StatusCode);
    }
}
