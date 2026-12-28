using ModelContextProtocol.Client;

namespace TerseSharp.E2ETests;

[Collection(nameof(WarningSolutionCollection))]
public sealed class BuildWarningsE2ETests : IAsyncLifetime
{
    private const string SourceProject = "Fixture.Warning";

    private static readonly string[] DeliberateWarningCodes = ["CS0169", "CS0414", "CS0219"];

    private static readonly string WarningRoot =
        Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "WarningSolution");

    private static readonly string CalculatorPath =
        Path.Combine(WarningRoot, "src", "Fixture.Warning", "Calculator.cs");

    private TerseServerProcess server = null!;

    public async ValueTask InitializeAsync() =>
        server = await TerseServerProcess.StartAsync(
            WarningRoot,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(WarningRoot, "WarningSolution.slnx")],
            TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => server.StopAsync();

    [Fact]
    public async Task Build_WhenTheSolutionCompilesWithWarnings_AnswersInOneLineAndNamesNone()
    {
        var text = await RebuiltAsync(new() { ["project"] = SourceProject });

        var verdict = text.Split('\n')[0];

        Assert.StartsWith("build ok  errors=0 warnings=3", verdict, StringComparison.Ordinal);
        Assert.All(text.Split('\n').Skip(1), line => Assert.True(ToolCensus.IsFraming(line), line));
        Assert.DoesNotContain("CS0169", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CS0414", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CS0219", text, StringComparison.Ordinal);
        Assert.True(verdict.Length < 120, text);
    }

    [Fact]
    public async Task Build_WhenVerboseIsAsked_ListsEveryWarningTheCompilerReported()
    {
        var text = await RebuiltAsync(new() { ["project"] = SourceProject, ["verbose"] = true });

        Assert.Contains("CS0169", text, StringComparison.Ordinal);
        Assert.Contains("CS0414", text, StringComparison.Ordinal);
        Assert.Contains("CS0219", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildAndRunTests_WithAWarningInAFileTheTreeChanged_CountItApartFromTheUnchangedOnes()
    {
        var fresh = Path.Combine(WarningRoot, "src", "Fixture.Warning", "FreshlyAdded.cs");
        var before = await RebuiltAsync(new() { ["project"] = SourceProject, ["force"] = true });

        try
        {
            await File.WriteAllTextAsync(fresh, "namespace Fixture.Warning;\n\npublic static class FreshlyAdded\n{\n    public static int Value()\n    {\n        var unread = 2;\n\n        return 1;\n    }\n}\n", TestContext.Current.CancellationToken);
            var after = await RebuiltAsync(new() { ["project"] = SourceProject, ["force"] = true });
            var run = await RebuiltAsync("run_tests", new() { ["timeoutSeconds"] = 600, ["force"] = true });

            Assert.StartsWith("build ok  errors=0 warnings=3 (0 in changed files) ", before, StringComparison.Ordinal);
            Assert.StartsWith("build ok  errors=0 warnings=4 (1 in changed files) ", after, StringComparison.Ordinal);
            Assert.Contains("build=ok errors=0 warnings=4 (1 in changed files)", run, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(fresh);
        }
    }

    [Fact]
    public async Task TheBuildAndTestFamily_IsDiscoveredFromTheAdvertisedSurface()
    {
        var family = await FamilyAsync();

        Assert.True(family.Length >= 4, "the discovered build/test family was too small: " + Named(family));
    }

    [Fact]
    public async Task EveryBuildAndTestTool_HidesTheCompilerWarningsUnlessVerboseIsAsked()
    {
        var family = await FamilyAsync();
        var leaking = new List<string>();
        var refused = new List<string>();

        Assert.True(family.Length >= 4, "the discovered build/test family was too small: " + Named(family));

        await RebuiltAsync("run_tests", []);

        foreach (var tool in family)
        {
            var text = await RebuiltAsync(tool, []);

            if (text.Contains("ERROR", StringComparison.Ordinal))
                refused.Add(tool + " -> " + text);

            if (Leaks(text))
                leaking.Add(tool + " -> " + text);
        }

        Assert.True(refused.Count is 0, "tools that never reached a build, so the sweep proved nothing: " + string.Join(" | ", refused));
        Assert.True(leaking.Count is 0, "tools returning a compiler warning without verbose: " + string.Join(" | ", leaking));
    }

    private async Task<string[]> FamilyAsync()
    {
        var surface = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        return [.. surface.Where(Scoped).Select(tool => tool.Name).Order(StringComparer.Ordinal)];
    }

    private static string Named(string[] family) =>
        family.Length is 0 ? "(none)" : string.Join(", ", family);

    private static bool Scoped(McpClientTool tool) =>
        Declares(tool, "configuration") && Declares(tool, "targetFramework") && Declares(tool, "properties");

    private static bool Declares(McpClientTool tool, string parameter) =>
        tool.JsonSchema.TryGetProperty("properties", out var properties)
        && properties.TryGetProperty(parameter, out _);

    private static bool Leaks(string text) =>
        text.Contains(": warning ", StringComparison.Ordinal)
        || DeliberateWarningCodes.Any(code => text.Contains(code, StringComparison.Ordinal));

    private Task<string> RebuiltAsync(Dictionary<string, object?> arguments) => RebuiltAsync("build", arguments);

    private Task<string> RebuiltAsync(string tool, Dictionary<string, object?> arguments)
    {
        File.SetLastWriteTimeUtc(CalculatorPath, DateTime.UtcNow);

        return server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Build_WithAnMsBuildProperty_AppliesItToTheBuild()
    {
        var text = await RebuiltAsync(new() { ["properties"] = new[] { "TreatWarningsAsErrors=true" } });

        Assert.Contains("exitCode=1", text, StringComparison.Ordinal);
        Assert.Contains("CS0169", text, StringComparison.Ordinal);
        Assert.DoesNotContain("build ok", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--interactive")]
    [InlineData("")]
    [InlineData("=NoName")]
    [InlineData("NoSeparator")]
    [InlineData(null)]
    public async Task Build_WithAPropertyThatIsNotNameEqualsValue_IsRefusedWithARemedy(string? property)
    {
        var text = await server.CallAsync(
            "build",
            new() { ["properties"] = new[] { property } },
            TestContext.Current.CancellationToken);

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("is not Name=Value", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAnMsBuildProperty_AppliesItToTheBuildUnderTheRun()
    {
        var text = await RebuiltAsync("run_tests", new() { ["properties"] = new[] { "TreatWarningsAsErrors=true" } });

        Assert.Contains("CS0169", text, StringComparison.Ordinal);
        Assert.DoesNotContain("run_tests PASSED", text, StringComparison.Ordinal);
        Assert.DoesNotContain("build=ok", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_WithAnMsBuildProperty_AppliesItToTheBuildUnderTheListing()
    {
        var text = await RebuiltAsync("list_tests", new() { ["properties"] = new[] { "TreatWarningsAsErrors=true" } });

        Assert.Contains("CS0169", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithScope_KeepsOnlyThatHalfOfTheSolution()
    {
        var production = Path.Combine("Fixture.Warning", "Calculator.cs");

        await LoadedWholeAsync();

        var both = await server.CallAsync("search_symbols", new() { ["query"] = "Calculator" }, TestContext.Current.CancellationToken);
        var source = await server.CallAsync("search_symbols", new() { ["query"] = "Calculator", ["scope"] = "src" }, TestContext.Current.CancellationToken);
        var tests = await server.CallAsync("search_symbols", new() { ["query"] = "Calculator", ["scope"] = "test" }, TestContext.Current.CancellationToken);
        var wrong = await server.CallAsync("search_symbols", new() { ["query"] = "Calculator", ["scope"] = "production" }, TestContext.Current.CancellationToken);

        Assert.Contains("more in test projects - scope=test", both, StringComparison.Ordinal);
        Assert.DoesNotContain("CalculatorTests.cs", both, StringComparison.Ordinal);
        Assert.Contains(production, both, StringComparison.Ordinal);
        Assert.Contains(production, source, StringComparison.Ordinal);
        Assert.DoesNotContain("CalculatorTests.cs", source, StringComparison.Ordinal);
        Assert.Contains("CalculatorTests.cs", tests, StringComparison.Ordinal);
        Assert.DoesNotContain(production, tests, StringComparison.Ordinal);
        Assert.True(source.Length < both.Length, source);
        Assert.Contains("ERROR InvalidArgument", wrong, StringComparison.Ordinal);
        Assert.Contains("scope=src, scope=test", wrong, StringComparison.Ordinal);
    }

    private async Task LoadedWholeAsync()
    {
        await server.CallAsync("build", [], TestContext.Current.CancellationToken);

        await server.CallAsync(
            "load_workspace",
            new() { ["path"] = Path.Combine(WarningRoot, "WarningSolution.slnx"), ["reload"] = true },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Build_AfterAFailedBuildOfTheWholeSolution_StillReportsOnlyTheWarningsOfTheProjectItWasScopedTo()
    {
        await RebuiltAsync(new() { ["properties"] = new[] { "TreatWarningsAsErrors=true" } });

        var text = await RebuiltAsync(new() { ["project"] = SourceProject });

        Assert.StartsWith("build ok  errors=0 warnings=3", text.Split('\n')[0], StringComparison.Ordinal);
        Assert.All(text.Split('\n').Skip(1), line => Assert.True(ToolCensus.IsFraming(line), line));
    }

    [Fact]
    public async Task Build_WithNothingWrittenWhileItRan_CarriesNoStaleMarker()
    {
        var text = await RebuiltAsync(new() { ["project"] = SourceProject });

        Assert.DoesNotContain("STALE", text, StringComparison.Ordinal);
    }
}
