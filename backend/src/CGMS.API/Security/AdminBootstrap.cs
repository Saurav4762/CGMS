using System.Data;
using System.Text;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CGMS.API.Security;

internal static class AdminBootstrap
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        if (args is not [_, var email, var displayName])
        {
            Console.Error.WriteLine("Usage: create-admin <email> <display-name>");
            return 1;
        }

        email = email.Trim();
        displayName = displayName.Trim();
        var normalizedEmail = AccountLogin.NormalizeEmail(email);
        if (normalizedEmail is null || displayName.Length is 0 or > 200)
        {
            Console.Error.WriteLine("Provide a valid email and a display name of 1 to 200 characters.");
            return 1;
        }

        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<CgmsDbContext>();
        var roleId = await database.Roles.Where(role => role.Name == RoleNames.SystemAdministrator)
            .Select(role => (Guid?)role.Id).SingleOrDefaultAsync();
        if (roleId is null)
        {
            Console.Error.WriteLine("The SystemAdministrator role is missing. Apply the CGMS migrations first.");
            return 1;
        }

        var adminGrants = database.UserRoles.Where(grant => grant.RoleId == roleId && grant.DepartmentId == null);
        if (await adminGrants.AnyAsync())
        {
            Console.Error.WriteLine("A system administrator is already assigned.");
            return 1;
        }

        var password = ReadPassword("New admin password: ");
        if (password is null || password.Length is < AccountLogin.MinPasswordLength or > AccountLogin.MaxPasswordLength)
        {
            Console.Error.WriteLine("Use a password of 12 to 1024 characters.");
            return 1;
        }

        if (!Console.IsInputRedirected && ReadPassword("Confirm admin password: ") != password)
        {
            Console.Error.WriteLine("The passwords did not match.");
            return 1;
        }

        var user = new User { Email = email, NormalizedEmail = normalizedEmail, DisplayName = displayName };
        user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>()
            .HashPassword(user, password);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (await adminGrants.AnyAsync())
            {
                Console.Error.WriteLine("A system administrator is already assigned.");
                return 1;
            }

            if (await database.Users.AnyAsync(account =>
                account.NormalizedEmail == normalizedEmail || account.Email.ToUpper() == normalizedEmail))
            {
                Console.Error.WriteLine("An account with that email already exists.");
                return 1;
            }

            database.Users.Add(user);
            database.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId.Value });
            await database.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception exception) when (IsConcurrentChange(exception))
        {
            Console.Error.WriteLine("The account or role assignments changed during setup. Run the command again to check.");
            return 1;
        }

        Console.WriteLine("Created the first CGMS system administrator.");
        return 0;
    }

    private static bool IsConcurrentChange(Exception exception) =>
        (exception as PostgresException ?? exception.InnerException as PostgresException)?.SqlState
            is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation;

    private static string? ReadPassword(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        Console.Write(prompt);
        var password = new StringBuilder();
        ConsoleKeyInfo key;
        while ((key = Console.ReadKey(intercept: true)).Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace && password.Length > 0)
            {
                password.Length--;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }

        Console.WriteLine();
        return password.ToString();
    }
}
