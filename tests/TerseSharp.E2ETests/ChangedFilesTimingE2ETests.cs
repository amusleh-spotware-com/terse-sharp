using System.Text.RegularExpressions;

namespace TerseSharp.E2ETests;

public sealed partial class ChangedFilesTimingE2ETests : IAsyncLifetime
{
    [GeneratedRegex(@"\ntiming stamp=0 probe=\d+ queue=\d+ numstat=0 name-status=0 ls-files=0$")]
    private static partial Regex ProbeAlone { get; }

    [GeneratedRegex(@"\ntiming stamp=0 probe=\d+ queue=\d+ numstat=\d+ name-status=\d+ ls-files=\d+$")]
    private static partial Regex EveryPhase { get; }

    private static readonly string FixtureRoot = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution");

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync() =>
        server = await TerseServerProcess.StartAsync(
            FixtureRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(FixtureRoot, "FixtureSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_LISTING_TIMING_MS"] = "0" },
            TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => server.StopAsync();

    [Fact]
    public async Task ChangedFiles_OverTheSlowThreshold_NamesEveryGitPhase_AndItsUnchangedReplayCarriesNoStaleTiming()
    {
        var arguments = new Dictionary<string, object?> { ["path"] = "notes.md" };

        var first = await CallAsync("changed_files", [with(arguments)]);
        var second = first;

        for (var attempt = 0; attempt < 150 && !second.Contains("UNCHANGED", StringComparison.Ordinal); attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            second = await CallAsync("changed_files", [with(arguments)]);
        }

        Assert.Equal(1, first.Split("\ntiming stamp=").Length - 1);
        Assert.Contains(" numstat=", first, StringComparison.Ordinal);
        Assert.Contains(" name-status=", first, StringComparison.Ordinal);
        Assert.Contains(" ls-files=", first, StringComparison.Ordinal);
        Assert.Contains("UNCHANGED - no watcher event and no git state change", second, StringComparison.Ordinal);
        Assert.DoesNotContain("\ntiming ", second, StringComparison.Ordinal);
    }

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    [Fact]
    public async Task SearchTextAndSearchRegex_OverTheSlowThreshold_EndWithOneTimingLineNamingTheIndexAndScanPhases()
    {
        var literal = await CallAsync("search_text", new() { ["query"] = "OrderService", ["glob"] = "src/**/*.cs" });
        var expression = await CallAsync("search_regex", new() { ["query"] = "class \\w+Service", ["glob"] = "src/**/*.cs" });

        Assert.Contains("OrderService", literal, StringComparison.Ordinal);
        Assert.Matches(@"^timing index=\d+ scan=\d+ files=[1-9]\d*$", Assert.Single(literal.Split('\n'), line => line.StartsWith("timing ", StringComparison.Ordinal)));
        Assert.Matches(@"^timing index=\d+ scan=\d+ files=[1-9]\d*$", Assert.Single(expression.Split('\n'), line => line.StartsWith("timing ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ChangedFiles_OnACleanRoot_AnswersZeroFilesFromTheProbeAlone_AndADirtyRootStillListsEveryKind()
    {
        var root = Directory.CreateTempSubdirectory("terse-e2e-probe-").FullName;

        try
        {
            await GitToolsE2ETests.RunGitAsync(root, "init", "--quiet", "--initial-branch=main");
            await File.WriteAllTextAsync(Path.Combine(root, "a.md"), "one\n", TestContext.Current.CancellationToken);
            await GitToolsE2ETests.RunGitAsync(root, "-c", "core.autocrlf=false", "add", "-A");
            await GitToolsE2ETests.RunGitAsync(root, "-c", "user.email=terse@example.com", "-c", "user.name=terse", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", "commit", "--no-verify", "--quiet", "-m", "base");

            var clean = await CallAsync("changed_files", new() { ["root"] = root });

            await File.AppendAllTextAsync(Path.Combine(root, "a.md"), "two\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(root, "b.md"), "new\n", TestContext.Current.CancellationToken);

            var dirty = await CallAsync("changed_files", new() { ["root"] = root });

            Assert.StartsWith("0 files", clean, StringComparison.Ordinal);
            Assert.True(ProbeAlone.IsMatch(clean), clean);
            Assert.Contains("a.md  +1 -0 M", dirty, StringComparison.Ordinal);
            Assert.Contains("b.md  +1 -0 ?", dirty, StringComparison.Ordinal);
            Assert.True(EveryPhase.IsMatch(dirty), dirty);
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);

            Directory.Delete(root, recursive: true);
        }
    }
}
