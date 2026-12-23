using System.Diagnostics;
using System.Text.Json;

namespace TerseSharp.E2ETests;

public sealed class ServerPresenceE2ETests : IDisposable
{
    private readonly string sandbox = Directory.CreateTempSubdirectory("terse-e2e-presence-").FullName;

    public ServerPresenceE2ETests()
    {
        Directory.CreateDirectory(Path.Combine(sandbox, ".git"));
        File.WriteAllText(Path.Combine(sandbox, "App.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        File.WriteAllText(Path.Combine(sandbox, "A.cs"), "class A;");
    }

    private string LiveFolder => Path.Combine(sandbox, ".terse", "live");

    [Fact]
    public async Task TheGuard_DeniesWhileTheServerIsConnectedAndLetsBuiltInsThroughOnceItIsGone()
    {
        var before = await GuardAsync("cat A.cs");
        var server = await ServeAsync();
        await server.CallAsync("list_workspaces", [], TestContext.Current.CancellationToken);
        Assert.Single(Directory.GetFiles(LiveFolder, "*.json"));
        var connected = await GuardAsync("cat A.cs");

        await server.StopAsync();
        Assert.Empty(Directory.GetFiles(LiveFolder, "*.json"));
        var gone = await GuardAsync("cat A.cs");

        Assert.Contains("\"permissionDecision\":\"deny\"", before, StringComparison.Ordinal);
        Assert.Contains("\"permissionDecision\":\"deny\"", connected, StringComparison.Ordinal);
        Assert.DoesNotContain("/mcp", connected, StringComparison.Ordinal);
        Assert.DoesNotContain("\"deny\"", gone, StringComparison.Ordinal);
        Assert.Contains("terse-sharp is not connected", gone, StringComparison.Ordinal);
        Assert.Contains("reconnect it with /mcp", gone, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_NamesTheRunningServerItsDirectoryAndTheCommandAndChangesNothing()
    {
        var server = await ServeAsync();

        try
        {
            await server.CallAsync("list_workspaces", [], TestContext.Current.CancellationToken);

            var pid = Path.GetFileNameWithoutExtension(Assert.Single(Directory.GetFiles(LiveFolder, "*.json")));
            var answer = await RunAsync(string.Empty, "update");

            Assert.StartsWith("installed ", answer, StringComparison.Ordinal);
            Assert.Contains("latest unknown", answer, StringComparison.Ordinal);
            Assert.Contains("server pid=" + pid + " since=", answer, StringComparison.Ordinal);
            Assert.Contains("directory=" + JsonSerializer.Deserialize<JsonElement>(await File.ReadAllTextAsync(Path.Combine(LiveFolder, pid + ".json"), TestContext.Current.CancellationToken)).GetProperty("Directory").GetString(), answer, StringComparison.Ordinal);
            Assert.Contains("dotnet tool update -g TerseSharp", answer, StringComparison.Ordinal);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    public void Dispose() => TerseTempSolution.Delete(sandbox);

    private Task<TerseServerProcess> ServeAsync() => TerseServerProcess.StartAsync(
        sandbox,
        [TerseServerFixture.ServerAssemblyPath(), "serve"],
        new Dictionary<string, string> { ["TERSE_UPDATE"] = "0", ["TERSE_HOME"] = sandbox },
        TestContext.Current.CancellationToken);

    private Task<string> GuardAsync(string command) =>
        RunAsync(JsonSerializer.Serialize(new { tool_name = "Bash", tool_input = new { command }, cwd = sandbox }), "guard");

    private async Task<string> RunAsync(string payload, string verb)
    {
        var start = new ProcessStartInfo("dotnet", [TerseServerFixture.ServerAssemblyPath(), verb])
        {
            WorkingDirectory = sandbox,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };

        start.Environment["TERSE_UPDATE"] = "0";
        start.Environment["TERSE_GUARD_LOG"] = string.Empty;
        start.Environment["TERSE_HOME"] = sandbox;
        start.Environment.Remove("CLAUDE_PROJECT_DIR");

        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start");

        await process.StandardInput.WriteAsync(payload);
        process.StandardInput.Close();

        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        return output;
    }
}
