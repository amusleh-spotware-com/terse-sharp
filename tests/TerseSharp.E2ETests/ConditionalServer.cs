namespace TerseSharp.E2ETests;

public sealed class ConditionalServer : IAsyncLifetime
{
    private static readonly string Fixture =
        Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", ConditionalBuildE2ETests.Fixture);

    private readonly string root = Path.Combine(TerseSharp.Core.PathBoundary.RealPath(Path.GetTempPath()), "terse-e2e-conditional-" + Guid.NewGuid().ToString("N"));

    private TerseServerProcess server = null!;

    public string SolutionPath => Path.Combine(root, "ConditionalSolution.slnx");

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Fixture, root);
        Directory.CreateDirectory(Path.Combine(root, ".git"));

        server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", SolutionPath],
            TestContext.Current.CancellationToken);

        var built = await CallAsync("build", []);

        Assert.True(built.StartsWith("build ok", StringComparison.Ordinal), built);
    }

    public async ValueTask DisposeAsync()
    {
        await server.StopAsync();
        TerseTempSolution.Delete(root);
    }

    public Task<string> CallAsync(string tool, Dictionary<string, object?> arguments) =>
        server.CallAsync(tool, arguments, TestContext.Current.CancellationToken);

    public async Task<string> LoadedAsync(string? targetFramework = null, string? configuration = null)
    {
        await CallAsync("unload_workspace", new() { ["path"] = SolutionPath });

        foreach (var source in Directory.EnumerateFiles(Path.Combine(Fixture, "src"), "*.cs", SearchOption.AllDirectories).Where(IsWritten))
            File.Copy(source, Path.Combine(root, Path.GetRelativePath(Fixture, source)), overwrite: true);

        Dictionary<string, object?> arguments = new() { ["path"] = SolutionPath, ["targetFramework"] = targetFramework };

        if (configuration is not null)
            arguments["configuration"] = configuration;

        return await CallAsync("load_workspace", arguments);
    }

    public Task<string> SourceAsync(string project, string file) =>
        File.ReadAllTextAsync(Path.Combine(root, "src", project, file), TestContext.Current.CancellationToken);

    private static bool IsWritten(string source) =>
        !Path.GetRelativePath(Fixture, source).Split(Path.DirectorySeparatorChar).Contains("obj");
}
