using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace TerseSharp.DashboardTests;

internal sealed record CommandResult(int Exit, string Output);

internal sealed class DashboardProcess : IDisposable
{
    private const int StartAttempts = 5;
    private const string PortTaken = "the port is in use";
    private const string Announced = "dashboard  http://localhost:";

    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);

    private readonly Process process;

    private DashboardProcess(Process process, Uri address)
    {
        this.process = process;
        Address = address;
    }

    public Uri Address { get; }

    public string Key => Address.Fragment[1..];

    public static string Assembly { get; } = Path.Combine(AppContext.BaseDirectory, "terse.dll");

    public static async Task<DashboardProcess> StartAsync(string home, params string[] arguments)
    {
        for (var attempt = 1; ; attempt++)
        {
            var process = Launched(home, ["dashboard", "--no-browser", .. arguments is [] ? ["--port", FreePort().ToString(CultureInfo.InvariantCulture)] : arguments]);
            var line = await process.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(StartLimit, TestContext.Current.CancellationToken) ?? string.Empty;

            if (attempt < StartAttempts && line.EndsWith(PortTaken, StringComparison.Ordinal))
            {
                process.Dispose();
                continue;
            }

            Assert.StartsWith(Announced, line, StringComparison.Ordinal);

            return new(process, new Uri(line["dashboard  ".Length..]));
        }
    }

    public static async Task<CommandResult> RunAsync(string home, params string[] arguments)
    {
        using var process = Launched(home, arguments);

        process.StandardInput.Close();

        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        return new(process.ExitCode, await output + await error);
    }

    public static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);

        probe.Start();

        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    public async Task<int> AbandonedAsync()
    {
        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(StartLimit, TestContext.Current.CancellationToken);

        return process.ExitCode;
    }

    public void Stop()
    {
        if (process.HasExited)
            return;

        process.Kill(entireProcessTree: true);
        process.WaitForExit();
    }

    public void Dispose()
    {
        Stop();
        process.Dispose();
    }

    public static Process Launched(string home, IEnumerable<string> arguments, string owner = OwnerWatch.Input)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = home,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        start.ArgumentList.Add(Assembly);

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        start.Environment["TERSE_HOME"] = home;
        start.Environment["TERSE_UPDATE"] = "0";
        start.Environment[OwnerWatch.Variable] = owner;
        start.Environment.Remove("CLAUDE_CONFIG_DIR");

        return Process.Start(start) ?? throw new InvalidOperationException("terse did not start");
    }
}
