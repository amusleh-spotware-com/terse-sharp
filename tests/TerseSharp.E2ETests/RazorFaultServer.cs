namespace TerseSharp.E2ETests;

public sealed class RazorFaultServer : IAsyncLifetime
{
    private static readonly string Fixture = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "RazorSolution");

    private readonly string root = Path.Combine(TerseSharp.Core.PathBoundary.RealPath(Path.GetTempPath()), "terse-e2e-razor-" + Guid.NewGuid().ToString("N"));

    private TerseServerProcess server = null!;

    private string SolutionPath => Path.Combine(root, "RazorSolution.slnx");

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Fixture, root);
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        await WriteAsync("Faults.razor", RazorFaultsE2ETests.Faults);
        await WriteAsync("Routed.razor", RazorFaultsE2ETests.Routed);
        await WriteAsync("Secured.razor", RazorFaultsE2ETests.Secured);

        server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", SolutionPath],
            TestContext.Current.CancellationToken);

        var built = await CallAsync("build", []);

        Assert.True(built.StartsWith("build ok", StringComparison.Ordinal), built);

        await CallAsync("unload_workspace", new() { ["path"] = SolutionPath });
        await CallAsync("load_workspace", new() { ["path"] = SolutionPath });
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    public Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    private Task WriteAsync(string name, string content) => File.WriteAllTextAsync(
        Path.Combine(root, "src", "Fixture.Blazor", "Components", name),
        content,
        TestContext.Current.CancellationToken);
}
