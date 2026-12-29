namespace TerseSharp.E2ETests;

public sealed class ProtectedWriterE2ETests
{
    private const string Violation = "ERROR PolicyViolation";

    private const string Misnamed = "namespace Fixture.Trading;\n\npublic sealed class Renamed\n{\n    public int First() => 1;\n}\n";

    private const string Policy = """
        {
          "policy": {
            "bans": {
              "text": { "<LangVersion>": { "message": "the root props file sets it", "action": "reject", "paths": ["**/*.csproj"] } },
              "paths": {
                "**/Misnamed.cs": { "message": "ask its owner", "action": "reject" },
                "**/ShellView.xaml": { "message": "the designer owns it", "action": "reject" },
                "**/Card.razor.css": { "message": "the designer owns it", "action": "reject" },
                "**/Badge.razor": { "message": "the designer owns it", "action": "reject" },
                "src/New/": { "message": "no new project here", "action": "reject" }
              }
            }
          }
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("move_type_to_file", "typeSymbolId=T:Fixture.Trading.Renamed", "changes a file under **/Misnamed.cs, which bans.paths protects")]
    [InlineData("rename_symbol", "symbolId=ShellView.OnSubmitClicked|newName=OnSubmitPressed", "changes a file under **/ShellView.xaml, which bans.paths protects")]
    [InlineData("project_create", "project=src/New/New.csproj", "changes a file under src/New/, which bans.paths protects")]
    [InlineData("project_set_property", "project=src/Fixture.Trading/Fixture.Trading.csproj|name=LangVersion|value=14", "writes <LangVersion>, which bans.text forbids")]
    public async Task AWriter_ForWhatThePolicyRejects_LeavesEveryFileAsItWas(string tool, string arguments, string measured)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token, PreparedAsync);
        var before = await FilesAsync(solution.ProjectDirectory);

        var answer = await solution.CallAsync(tool, Arguments(arguments));

        Assert.Contains(Violation, answer, StringComparison.Ordinal);
        Assert.Contains(measured, answer, StringComparison.Ordinal);
        Assert.Equal(before, await FilesAsync(solution.ProjectDirectory));
        Assert.False(Directory.Exists(Path.Combine(solution.ProjectDirectory, "..", "New")));
    }

    [Fact]
    public async Task Format_OverAFolderWithAProtectedFileThatIsAlreadyClean_StillFormatsTheRest()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token, async root =>
        {
            await PreparedAsync(root);
            await File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Trading", "Untidy.cs"), "namespace Fixture.Trading;\n\npublic sealed class Untidy\n{\n        public int First() => 1;\n}\n", Token);
        });

        var answer = await solution.CallAsync("format", new() { ["paths"] = new[] { "src/Fixture.Trading/Misnamed.cs", "src/Fixture.Trading/Untidy.cs" } });

        Assert.DoesNotContain("TERSE173", answer, StringComparison.Ordinal);
        Assert.Contains("\n    public int First()", (await File.ReadAllTextAsync(Path.Combine(solution.ProjectDirectory, "Untidy.cs"), Token)).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WithAllowPolicyOverAProtectedView_LandsAndNamesWhatItSkipped()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, Token, PreparedAsync);

        var answer = await solution.CallAsync("rename_symbol", new() { ["symbolId"] = "ShellView.OnSubmitClicked", ["newName"] = "OnSubmitPressed", ["allowPolicy"] = true });

        Assert.Contains("WARNING policy overridden  TERSE173", answer, StringComparison.Ordinal);
        Assert.Contains("\"OnSubmitPressed\"", await File.ReadAllTextAsync(Path.Combine(solution.ProjectDirectory, "Views", "ShellView.xaml"), Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("T:Fixture.Blazor.Components.Badge", "changes a file under **/Badge.razor, which bans.paths protects")]
    [InlineData("T:Fixture.Blazor.Components.Card", "changes a file under **/Card.razor.css, which bans.paths protects")]
    public async Task RenameSymbol_ForAComponentWithAProtectedFile_IsRefused(string component, string measured)
    {
        var root = Directory.CreateTempSubdirectory("terse-protected-razor-").FullName;

        try
        {
            TerseTempSolution.Copy(RazorToolsE2ETests.FixtureRoot, root);
            Directory.CreateDirectory(Path.Combine(root, ".git"));
            await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Policy, Token);
            await File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Blazor", "Components", "Card.razor.css"), "p { }\n", Token);

            var server = await TerseServerProcess.StartAsync(root, [TerseServerFixture.ServerAssemblyPath(), "serve", "--workspace", Path.Combine(root, "RazorSolution.slnx")], Token);
            var answer = await server.CallAsync("rename_symbol", new() { ["symbolId"] = component, ["newName"] = "Panel" }, Token);
            var preview = await server.CallAsync("rename_symbol", new() { ["symbolId"] = component, ["newName"] = "Panel", ["dryRun"] = true, ["allowPolicy"] = true }, Token);

            await server.StopAsync();

            Assert.Contains(Violation, answer, StringComparison.Ordinal);
            Assert.Contains(measured, answer, StringComparison.Ordinal);
            Assert.Contains("WARNING policy overridden  TERSE173", preview, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(root, "src", "Fixture.Blazor", "Components", "Panel.razor")));
        }
        finally
        {
            TerseTempSolution.Delete(root);
        }
    }

    private static async Task PreparedAsync(string root)
    {
        await File.WriteAllTextAsync(Path.Combine(root, ".terse.json"), Policy, Token);
        await File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Trading", "Misnamed.cs"), Misnamed, Token);
    }

    private static Dictionary<string, object?> Arguments(string text) => text
        .Split('|')
        .Select(static pair => pair.Split('=', 2))
        .ToDictionary(static pair => pair[0], static pair => (object?)pair[1], StringComparer.Ordinal);

    private static async Task<string[]> FilesAsync(string directory)
    {
        var files = new List<string>();

        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Where(static file => !file.Contains("obj", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            files.Add(file + "\n" + await File.ReadAllTextAsync(file, Token));

        return [.. files];
    }
}
