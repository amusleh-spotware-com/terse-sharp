namespace TerseSharp.E2ETests;

public sealed class RazorFaultServer : IAsyncLifetime
{
    private static readonly string Fixture = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "RazorSolution");

    private readonly string root = Path.Combine(TerseSharp.Core.PathBoundary.RealPath(Path.GetTempPath()), "terse-e2e-razor-" + Guid.NewGuid().ToString("N"));

    private TerseServerProcess server = null!;

    private string SolutionPath => Path.Combine(root, "RazorSolution.slnx");

    public string PathOf(string relative) => Path.Combine(root, relative);

    public async ValueTask InitializeAsync()
    {
        TerseTempSolution.Copy(Fixture, root);
        Directory.CreateDirectory(Path.Combine(root, ".git"));
        await AddComponentsAsync();
        await AddApplicationAsync(Path.Combine(root, "src", "Fixture.Admin"), TestContext.Current.CancellationToken);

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

    private async Task AddComponentsAsync()
    {
        await WriteAsync("Faults.razor", RazorFaultsE2ETests.Faults);
        await WriteAsync("Routed.razor", RazorFaultsE2ETests.Routed);
        await WriteAsync("Secured.razor", RazorFaultsE2ETests.Secured);
        await WriteAsync(Path.Combine("..", "Pages", "Other.cshtml"), "@page\n<p>other</p>\n");
        await WriteAsync("Guarded.razor", RazorFaultsE2ETests.Guarded);
        await WriteAsync("Picker.razor", RazorFaultsE2ETests.Picker);
        await WriteAsync("Picked.razor", "<Picker TItem=\"string\" Value=\"@(\"a\")\" Bogus=\"1\" />\n");
        await WriteAsync("Columns.razor", RazorFaultsE2ETests.Columns);
        await WriteAsync("Tabled.razor", RazorFaultsE2ETests.Tabled);
        await WriteAsync("Nested.razor", RazorFaultsE2ETests.Nested);
    }

    private async Task AddApplicationAsync(string folder, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "Fixture.Admin.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "Program.cs"), "WebApplication.CreateBuilder(args).Build().Run();\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "Home.razor"), "@page \"/\"\n<h1>Admin</h1>\n", cancellationToken);
        await File.WriteAllTextAsync(
            SolutionPath,
            """
            <Solution>
              <Project Path="src/Fixture.Blazor/Fixture.Blazor.csproj" />
              <Project Path="src/Fixture.Admin/Fixture.Admin.csproj" />
            </Solution>
            """,
            cancellationToken);
    }

    private Task WriteAsync(string name, string content) => File.WriteAllTextAsync(
        Path.Combine(root, "src", "Fixture.Blazor", "Components", name),
        content,
        TestContext.Current.CancellationToken);
}
