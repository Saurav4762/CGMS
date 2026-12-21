using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using CGMS.Application.Common.Interfaces;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Demo;

public sealed class DemoWorkspace
{
    internal const string DatabaseName = "cgms_college_demo";
    internal const int ApiPort = 15040;
    internal const int FrontendPort = 5176;
    internal const string StudentId = "GM-DEMO-0007";
    internal const string StudentEmail = "student.demo@gm.test";
    internal static readonly DemoAccount[] Accounts =
    [
        new("Super Admin", "superadmin.demo@gm.test", RoleNames.SuperAdmin),
        new("System Administrator", "administrator.demo@gm.test", RoleNames.SystemAdministrator),
        new("Grievance Intake Officer", "intake.demo@gm.test", RoleNames.GrievanceIntakeOfficer, true),
        new("Case Officer", "caseofficer.demo@gm.test", RoleNames.CaseOfficer, true),
        new("Grievance Reviewer", "grievance.review.demo@gm.test", RoleNames.GrievanceReviewer, true),
        new("Compliance Manager", "compliance.manager.demo@gm.test", RoleNames.ComplianceManager),
        new("Compliance Owner", "compliance.owner.demo@gm.test", RoleNames.ComplianceOwner, true),
        new("Staff Filer", "filer.demo@gm.test", RoleNames.Filer)
    ];

    public bool Enabled { get; }
    private readonly Dictionary<string, string> passwords = Accounts.ToDictionary(account => account.Email,
        _ => Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)));

    internal string PasswordFor(DemoAccount account) => passwords[account.Email];

    public DemoWorkspace(bool enabled, string connectionString)
    {
        Enabled = enabled;
        if (!enabled) return;

        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        if (connection.Database != DatabaseName || !IsLocalHost(connection.Host))
            throw new InvalidOperationException($"Demo mode requires the local {DatabaseName} database.");

        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == ApiPort))
            throw new InvalidOperationException($"The demo API port {ApiPort} is already in use. Stop the existing demo before starting another.");
    }

    internal static string UseLocalDatabase(string connectionString)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        if (!IsLocalHost(connection.Host))
            throw new InvalidOperationException("The Viva Demo requires a local PostgreSQL connection.");
        connection.Database = DatabaseName;
        return connection.ConnectionString;
    }

    internal bool Allows(HttpContext context) => Enabled && IsLocalHost(context.Request.Host.Host) &&
        context.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address);

    private static bool IsLocalHost(string? host) =>
        host is not null && (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));

    internal async Task SeedAsync(CgmsDbContext database, IPasswordHashService hashes, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var sampleStudent = await database.Set<StudentRosterEntry>().SingleOrDefaultAsync(student => student.StudentNumber == StudentId, token);
        if (sampleStudent is null)
        {
            if (await database.Users.AnyAsync(token) || await database.SuperAdminAccounts.AnyAsync(token))
                throw new InvalidOperationException("Use an empty demo database for initial setup.");
            await DemoSampleData.AddAsync(database, account => hashes.Hash(PasswordFor(account)), token);
            await database.SaveChangesAsync(token);
        }
        else
        {
            sampleStudent.Faculty ??= "BCA-IT";
            var byEmail = Accounts.ToDictionary(account => account.Email);
            var emails = byEmail.Keys.ToArray();
            foreach (var user in await database.Users.Where(user => emails.Contains(user.Email)).ToListAsync(token))
                user.PasswordHash = hashes.Hash(PasswordFor(byEmail[user.Email]));
            foreach (var user in await database.SuperAdminAccounts.Where(user => emails.Contains(user.Email)).ToListAsync(token))
                user.PasswordHash = hashes.Hash(PasswordFor(byEmail[user.Email]));
        }

        await DemoStaffDepartments.ConfigureAsync(database, token);
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }

    internal sealed record DemoAccount(string Label, string Email, string Role, bool ShareForDemo = false);
}
