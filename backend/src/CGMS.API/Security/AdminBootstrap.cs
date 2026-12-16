using System.Text;
using CGMS.Application.Features.Administration;
using CGMS.Application.Features.Authentication;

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

        await using var scope = services.CreateAsyncScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();
        var preparation = await bootstrap.PrepareAsync(email, displayName);
        if (preparation.Account is null)
        {
            Console.Error.WriteLine(preparation.Error);
            return 1;
        }

        var password = ReadPassword("New admin password: ");
        if (password is null || !AccountLogin.IsValidPassword(password))
        {
            Console.Error.WriteLine(AccountLogin.PasswordLengthError);
            return 1;
        }

        if (!Console.IsInputRedirected && ReadPassword("Confirm admin password: ") != password)
        {
            Console.Error.WriteLine("The passwords did not match.");
            return 1;
        }

        var error = await bootstrap.CreateAsync(preparation.Account, password);
        if (error is not null)
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        Console.WriteLine("Created the first CGMS system administrator.");
        return 0;
    }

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
