using System.Diagnostics;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ProcessLineageTests
{
    private const string OuterScript = "@start /b cmd /c \"%~dp0inner.cmd\"\r\n@ping -n 60 127.0.0.1 >nul\r\n";
    private const string InnerScript = "@start /b ping -n 90 127.0.0.1\r\n@ping -n 16 127.0.0.1 >nul\r\n";

    [Fact]
    public async Task RunAsync_WhenTheMiddleOfTheTreeExitsBeforeTheDeadline_StopsTheProcessItLeftBehind()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS exposes no parent table to managed code, so only the live tree is stopped there");

        var scripts = Directory.CreateTempSubdirectory("terse-lineage-");

        try
        {
            var (shell, arguments) = await OrphaningAsync(scripts.FullName);
            var run = await ChildProcess.RunAsync(shell, arguments, AppContext.BaseDirectory, TimeSpan.FromSeconds(25), TestContext.Current.CancellationToken);

            Assert.True(run.TimedOut, "the outer command outlives the deadline, so the run must report a timeout");
            Assert.True(run.Drained, "the process whose parent had already exited still holds the output stream, so it outlived the run");
        }
        finally
        {
            scripts.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Stop_WhenTheProcessIdNowBelongsToALaterProcess_LeavesThatProcessRunning()
    {
        var (command, arguments) = OperatingSystem.IsWindows() ? ("ping", new[] { "-n", "60", "127.0.0.1" }) : ("sleep", ["60"]);

        using var running = Process.Start(ChildProcess.StartInfo(command, arguments, AppContext.BaseDirectory));

        Assert.NotNull(running);

        var tracked = Assert.NotNull(TrackedProcess.Identify(running));
        var exit = running.WaitForExitAsync(TestContext.Current.CancellationToken);

        (tracked with { Started = tracked.Started.AddMinutes(-5) }).Stop();

        await Assert.ThrowsAsync<TimeoutException>(() => exit.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

        tracked.Stop();

        await exit.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.True(running.HasExited);
    }

    [Theory]
    [InlineData("42 (Hang.Tests) S 17 42 42 0 -1", 17)]
    [InlineData("42 (odd ) name) R 9 42", 9)]
    [InlineData("42 (cut) S", null)]
    [InlineData("", null)]
    public void ParentOf_ForAStatLine_ReadsTheFieldAfterTheLastParenthesis(string stat, int? expected) =>
        Assert.Equal(expected, ProcessTable.ParentOf(stat));

    [Theory]
    [InlineData("dotnet", true)]
    [InlineData("VBCSCompiler", true)]
    [InlineData("MSBuild", true)]
    [InlineData("testhost", false)]
    [InlineData("Hang.Tests", false)]
    public void IsShared_OnlyForAHostAnotherBuildMayUse(string name, bool expected) =>
        Assert.Equal(expected, TrackedProcess.IsShared(name));

    private static async Task<(string Shell, string[] Arguments)> OrphaningAsync(string directory)
    {
        if (!OperatingSystem.IsWindows())
            return ("/bin/sh", ["-c", "sh -c 'sleep 90 & sleep 15' & sleep 60"]);

        var outer = Path.Combine(directory, "outer.cmd");

        await File.WriteAllTextAsync(outer, OuterScript, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, "inner.cmd"), InnerScript, TestContext.Current.CancellationToken);

        return ("cmd.exe", ["/c", outer]);
    }
}
