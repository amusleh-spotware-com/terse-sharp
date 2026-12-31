using System.Diagnostics;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class OrphanedBuildHostsTests
{
    private const string Pipe = "1867fea9-5d81-46d6-89f9-bf56be7ac774";
    private const string Pipes = @"\\.\pipe\";

    private static readonly DateTime Noon = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private static string Assembly => Path.Join(AppContext.BaseDirectory, "BuildHost-netcore", "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.dll");

    [Theory]
    [InlineData("dotnet", " " + Pipe + " \"\"", true)]
    [InlineData("dotnet", "\" " + Pipe + " en-US", true)]
    [InlineData("dotnet", "", false)]
    [InlineData("ildasm", " --out host.il --from " + Pipe, false)]
    public void IsOwn_OnlyForAHostOfThisFolderThatWasGivenAPipe(string command, string rest, bool expected) =>
        Assert.Equal(expected, OrphanedBuildHosts.IsOwn(command + " --roll-forward LatestMajor " + Assembly + rest, AppContext.BaseDirectory));

    [Fact]
    public void IsOwn_ForTheHostOfAnotherProduct_IsFalse() =>
        Assert.False(OrphanedBuildHosts.IsOwn("dotnet " + Assembly + " " + Pipe + " en-US", Path.Join(AppContext.BaseDirectory, "other")));

    [Fact]
    public void IsLeftBehind_OnlyWhereTheParentIdNowBelongsToALaterProcess()
    {
        var host = new TrackedProcess(42, Noon);

        Assert.True(OrphanedBuildHosts.IsLeftBehind(host, new TrackedProcess(7, Noon.AddSeconds(1))));
        Assert.False(OrphanedBuildHosts.IsLeftBehind(host, new TrackedProcess(7, Noon.AddSeconds(-1))));
        Assert.False(OrphanedBuildHosts.IsLeftBehind(host, null));
    }

    [Fact]
    public async Task End_WhenTheParentOfAWaitingHostIsKilled_EndsTheHostAndNotBefore()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("only Windows names the parent of a process after it is gone");

            return;
        }

        var pipe = Guid.NewGuid().ToString("D");
        var folder = Directory.CreateTempSubdirectory("terse-build-host-");
        var script = Path.Join(folder.FullName, "parent.cmd");

        await File.WriteAllTextAsync(script, "@start \"\" /b dotnet --roll-forward LatestMajor \"" + Assembly + "\" " + pipe + " \"\"\r\n@set /p wait=\r\n", TestContext.Current.CancellationToken);

        using var parent = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", script]) { CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true });

        Assert.NotNull(parent);
        Assert.True(await BecomesAsync(pipe, listening: true), "the build host never opened its pipe");

        OrphanedBuildHosts.End(AppContext.BaseDirectory, TestContext.Current.CancellationToken);

        Assert.True(await BecomesAsync(pipe, listening: true), "a host whose parent is alive was ended");

        parent.Kill();
        await parent.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.InRange(OrphanedBuildHosts.End(AppContext.BaseDirectory, TestContext.Current.CancellationToken), 1, int.MaxValue);
        Assert.True(await BecomesAsync(pipe, listening: false), "the host outlived the sweep");

        folder.Delete(recursive: true);
    }

    private static bool IsListening(string pipe) => Directory.EnumerateFiles(Pipes).Any(path => path.EndsWith(pipe, StringComparison.Ordinal));

    private static async Task<bool> BecomesAsync(string pipe, bool listening)
    {
        for (var attempt = 0; attempt < 150 && IsListening(pipe) != listening; attempt++)
            await Task.Delay(200, TestContext.Current.CancellationToken);

        return IsListening(pipe) == listening;
    }
}
