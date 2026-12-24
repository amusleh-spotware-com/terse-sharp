using System.Diagnostics;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class HangReportE2ETests
{
    private const string HangingProject = "Hang.Tests";

    private static readonly string HangRoot =
        Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "HangSolution");

    [Fact]
    public async Task RunTests_WhenATestNeverFinishes_NamesThatTestInsteadOfAnsweringNothing()
    {
        var server = await TerseServerProcess.StartAsync(
            HangRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(HangRoot, "HangSolution.slnx")],
            TestContext.Current.CancellationToken);

        try
        {
            var built = await CallAsync(server, "build", []);
            var before = HostIds();
            var text = await CallAsync(server, "run_tests", new() { ["project"] = HangingProject, ["noBuild"] = true, ["timeoutSeconds"] = 40 });

            Assert.DoesNotContain("ERROR", built, StringComparison.Ordinal);
            Assert.DoesNotContain("PASSED", text, StringComparison.Ordinal);
            Assert.Contains("WARNING the run was stopped while these test(s) were still running", text, StringComparison.Ordinal);
            Assert.Contains("Hang.Tests.HangingTests.NeverFinishes", text, StringComparison.Ordinal);
            Assert.Empty(await LeftBehindAsync(before));
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static HashSet<int> HostIds() => [.. Process.GetProcessesByName(HangingProject).Select(static process => process.Id)];

    private static async Task<int[]> LeftBehindAsync(HashSet<int> before)
    {
        if (OperatingSystem.IsMacOS())
            return [];

        for (var attempt = 0; attempt < 20 && !HostIds().IsSubsetOf(before); attempt++)
            await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken);

        return [.. HostIds().Except(before)];
    }

    private static Task<string> CallAsync(TerseServerProcess server, string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    [Fact]
    public async Task RunTests_WhenTheDeadlineExpiresBeforeAnyResult_KeepsWhatTheRunHadAlreadyPrinted()
    {
        var server = await TerseServerProcess.StartAsync(
            HangRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(HangRoot, "HangSolution.slnx")],
            TestContext.Current.CancellationToken);

        try
        {
            var built = await CallAsync(server, "build", []);
            var before = HostIds();
            var text = await CallAsync(server, "run_tests", new() { ["project"] = HangingProject, ["noBuild"] = true, ["timeoutSeconds"] = 20 });

            Assert.DoesNotContain("ERROR", built, StringComparison.Ordinal);
            Assert.Contains("FAILED timed out after", text, StringComparison.Ordinal);
            Assert.Contains("raise timeoutSeconds", text, StringComparison.Ordinal);
            Assert.Contains("TERSE_HANG_FIXTURE_MARKER", text, StringComparison.Ordinal);
            Assert.Empty(await LeftBehindAsync(before));
        }
        finally
        {
            await server.StopAsync();
        }
    }
}
