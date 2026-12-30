using System.Diagnostics;
using System.Net.NetworkInformation;
using CGMS.API.Demo;

namespace CGMS.API;

internal sealed class LocalDevelopmentServices(IHostEnvironment environment, DemoWorkspace demo, ILogger<LocalDevelopmentServices> logger)
    : IHostedService, IDisposable
{
    private readonly List<Process> started = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var frontend = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "..", "frontend"));
        var vite = Path.Combine(frontend, "node_modules", "vite", "bin", "vite.js");
        var frontendPort = demo.Enabled ? DemoWorkspace.FrontendPort : 5174;
        var frontendHost = demo.Enabled ? "127.0.0.1" : "localhost";
        var frontendUrl = $"http://{frontendHost}:{frontendPort}/";
        var mailDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CGMS", "Mailpit");
        var mailpit = Path.Combine(mailDirectory, "mailpit.exe");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        try
        {
            if (!Listening(8025) && !Listening(1025))
            {
                Directory.CreateDirectory(mailDirectory);
                Start(File.Exists(mailpit) ? mailpit : "mailpit", mailDirectory,
                    "--listen", "127.0.0.1:8025", "--smtp", "127.0.0.1:1025",
                    "--database", "inbox.db", "--disable-version-check");
            }
            await WaitForService(client, "http://127.0.0.1:8025/api/v1/info", "\"DatabaseSize\"", cancellationToken);
            if (!Listening(1025)) throw new InvalidOperationException("Mailpit SMTP must listen on port 1025.");

            if (!Listening(frontendPort))
            {
                if (!File.Exists(vite)) throw new InvalidOperationException($"Run npm install in {frontend} first.");
                StartFrontend(frontend, vite, frontendHost, frontendPort);
            }
            await WaitForService(client, frontendUrl, "/@vite/client", cancellationToken);
            logger.LogInformation("CGMS {FrontendUrl}   Mailpit http://127.0.0.1:8025/", frontendUrl);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static bool Listening(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == port);

    private void Start(string executable, string directory, params string[] arguments)
    {
        var settings = new ProcessStartInfo(executable) { WorkingDirectory = directory, CreateNoWindow = true };
        foreach (var argument in arguments) settings.ArgumentList.Add(argument);
        started.Add(Process.Start(settings) ?? throw new InvalidOperationException($"Could not start {executable}."));
    }

    private void StartFrontend(string frontend, string vite, string frontendHost, int frontendPort)
    {
        var settings = new ProcessStartInfo("node") { WorkingDirectory = frontend, CreateNoWindow = true };
        foreach (var argument in new[] { vite, "--host", frontendHost, "--port", frontendPort.ToString(), "--strictPort" })
            settings.ArgumentList.Add(argument);
        if (demo.Enabled)
        {
            settings.ArgumentList.Add("--bypass-lock");
            settings.Environment["CGMS_API_URL"] = $"http://127.0.0.1:{DemoWorkspace.ApiPort}";
        }
        started.Add(Process.Start(settings) ?? throw new InvalidOperationException("Could not start Vite."));
    }

    private async Task WaitForService(HttpClient client, string address, string marker, CancellationToken token)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (started.Any(process => process.HasExited))
                throw new InvalidOperationException($"A local service exited while starting {address}. Check the console output.");
            try
            {
                var response = await client.GetStringAsync(address, token);
                if (response.Contains(marker, StringComparison.Ordinal)) return;
                throw new InvalidOperationException($"Another application is serving {address}. Stop it and retry.");
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) when (!token.IsCancellationRequested) { }
            await Task.Delay(250, token);
        }
        throw new InvalidOperationException($"Could not reach {address}. Check the port and retry.");
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        foreach (var process in started)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.Dispose();
        }
        started.Clear();
    }
}
