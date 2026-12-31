using System.Diagnostics;

namespace TerseSharp.E2ETests;

public sealed class OrphanedBuildHostE2ETests
{
    [Fact]
    public async Task FirstCall_WhereAKilledServerLeftABuildHostWaiting_EndsThatHost()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows names the parent of a process after it is gone");

        var pipe = Guid.NewGuid().ToString("D");
        var root = Directory.CreateTempSubdirectory("terse-orphan-").FullName;
        var script = Path.Join(root, "parent.cmd");
        var output = Path.GetDirectoryName(TerseServerFixture.ServerAssemblyPath());
        var host = Path.Join(output, "BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.dll");

        await File.WriteAllTextAsync(script, "@start \"\" /b dotnet --roll-forward LatestMajor \"" + host + "\" " + pipe + " \"\"\r\n@set /p wait=\r\n", TestContext.Current.CancellationToken);

        using var parent = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", script]) { CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true });

        Assert.NotNull(parent);
        Assert.True(await BecomesAsync(pipe, listening: true), "the build host never opened its pipe");

        parent.Kill();
        await parent.WaitForExitAsync(TestContext.Current.CancellationToken);

        var server = await TerseServerProcess.StartAsync(root, [TerseServerFixture.ServerAssemblyPath(), "serve"], TestContext.Current.CancellationToken);

        try
        {
            await server.CallAsync("list_workspaces", [], TestContext.Current.CancellationToken);

            Assert.True(await BecomesAsync(pipe, listening: false), "the host of the killed parent is still waiting on its pipe");
        }
        finally
        {
            await server.StopAsync();
            TerseTempSolution.Delete(root);
        }
    }

    private static bool IsListening(string pipe) => Directory.EnumerateFiles(@"\\.\pipe\").Any(path => path.EndsWith(pipe, StringComparison.Ordinal));

    private static async Task<bool> BecomesAsync(string pipe, bool listening)
    {
        for (var attempt = 0; attempt < 150 && IsListening(pipe) != listening; attempt++)
            await Task.Delay(200, TestContext.Current.CancellationToken);

        return IsListening(pipe) == listening;
    }
}
