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
        Assert.Equal(expected, BuildHostCommand.IsOwn(command + " --roll-forward LatestMajor " + Assembly + rest, AppContext.BaseDirectory));

    [Fact]
    public void IsOwn_ForTheHostOfAnotherProduct_IsFalse() =>
        Assert.False(BuildHostCommand.IsOwn("dotnet " + Assembly + " " + Pipe + " en-US", Path.Join(AppContext.BaseDirectory, "other")));

    [Theory]
    [InlineData("tersesharp/0.94.0/tersesharp.win-x64/0.94.0/tools/net11.0/win-x64", true)]
    [InlineData("tersesharp/0.96.0-alpha.0.3/tersesharp.win-x64/0.96.0-alpha.0.3/tools/net11.0/win-x64", true)]
    [InlineData("TerseSharp/0.86.0/tersesharp/0.86.0/tools/net11.0/any", true)]
    [InlineData("othertool/1.0.0/othertool/1.0.0/tools/net11.0/any", false)]
    [InlineData("tersesharp.other/1.0.0/tersesharp.other/1.0.0/tools/net11.0/any", false)]
    [InlineData("tersesharp/../othertool/1.0.0/tools/net11.0/any", false)]
    public void IsOwn_ForAServerOfTheToolStore_CoversEveryInstalledVersionOfTheToolAndNoOtherTool(string folder, bool expected)
    {
        var core = "dotnet --roll-forward LatestMajor \"" + Stored(folder, "BuildHost-netcore", ".dll") + "\" ";
        var framework = "\"" + Stored(folder, "BuildHost-net472", ".exe") + "\" ";
        var running = Path.Join(Store, "tersesharp", "0.95.0", "tersesharp.win-x64", "0.95.0", "tools", "net11.0", "win-x64");

        Assert.Equal(expected, BuildHostCommand.IsOwn(core + Pipe + " \"\"", running));
        Assert.Equal(expected, BuildHostCommand.IsOwn(framework + Pipe + " \"\"", running + Path.DirectorySeparatorChar));
        Assert.False(BuildHostCommand.IsOwn(core, running));
        Assert.False(BuildHostCommand.IsOwn(core + Pipe + " \"\"", AppContext.BaseDirectory));
    }

    private static string Store => Path.Join(AppContext.BaseDirectory, ".store");

    private static string Stored(string folder, string kind, string extension) =>
        Path.Join(Store, folder.Replace('/', Path.DirectorySeparatorChar), kind, "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost" + extension);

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
