namespace TerseSharp.E2ETests;

public sealed class UnrestoredScopeE2ETests : IAsyncLifetime
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-e2e-scope-").FullName;

    private TerseServerProcess server = null!;

    private string Fresh => Path.Combine(root, "fresh");

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "SelectionSolution"), Fresh);
        Directory.CreateDirectory(Path.Combine(Fresh, ".git"));

        server = await TerseServerProcess.StartAsync(
            Fresh,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(Fresh, "SelectionSolution.slnx")],
            new Dictionary<string, string> { ["TERSE_UPDATE"] = "0", ["TERSE_HOME"] = root },
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    [Theory]
    [InlineData("search_text")]
    [InlineData("search_regex")]
    public async Task Search_WithScopeOnASolutionNeverRestored_StillTellsTheTestsFromTheSources(string tool)
    {
        var status = await CallAsync("workspace_status", []);
        var src = await CallAsync(tool, new() { ["query"] = "namespace", ["scope"] = "src" });
        var test = await CallAsync(tool, new() { ["query"] = "namespace", ["scope"] = "test" });

        Assert.Contains("restore=missing in 3 project(s)", status, StringComparison.Ordinal);
        Assert.Contains("Adder.cs", src, StringComparison.Ordinal);
        Assert.DoesNotContain("Selection.Core.Tests", src, StringComparison.Ordinal);
        Assert.Contains("AdderTests.cs", test, StringComparison.Ordinal);
        Assert.Contains("StandaloneTests.cs", test, StringComparison.Ordinal);
        Assert.DoesNotContain("Adder.cs", test, StringComparison.Ordinal);
    }

    private Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);
}
