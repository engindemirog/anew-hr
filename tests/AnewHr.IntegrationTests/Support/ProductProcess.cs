using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AnewHr.IntegrationTests.Support;

/// <summary>
/// The product's own program as a separate process (<c>dotnet AnewHr.WebAPI.dll [args]</c>) in Production mode, on a
/// free loopback port, with the given settings as environment variables. It is expected to exit by itself; it is
/// killed with its tree if it outlives the limit (Resource hygiene 1).
/// </summary>
public static class ProductProcess
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public sealed record Run(int ExitCode, string Output, int Port);

    public static async Task<Run> RunAsync(IEnumerable<string> args, IReadOnlyDictionary<string, string> environment)
    {
        int port = FreePort();
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "AnewHr.WebAPI.dll"));
        foreach (string arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
        foreach ((string name, string value) in environment)
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => { lock (output) { output.AppendLine(e.Data); } };
        process.ErrorDataReceived += (_, e) => { lock (output) { output.AppendLine(e.Data); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            limit.CancelAfter(Limit);
            await process.WaitForExitAsync(limit.Token);
            process.WaitForExit(); // drains the redirected output
            lock (output)
            {
                return new Run(process.ExitCode, output.ToString(), port);
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
