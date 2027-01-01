using System.Text.RegularExpressions;

namespace TerseSharp.E2ETests;

public sealed partial class WorkspaceRoutingE2ETests : IAsyncLifetime
{
    private readonly string root = Directory.CreateTempSubdirectory("terse-routing-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Home => Path.Combine(root, "home", "Demo.slnx");

    private string Other => Path.Combine(root, "other", "Demo.slnx");

    private string Nested => Path.Combine(root, "home", "nested", "Nested.slnx");

    private string First => Path.Combine(root, "P1", "P1.slnx");

    private string Second => Path.Combine(root, "P2", "P2.slnx");

    public async ValueTask InitializeAsync() => await RoutingTrees.WriteAsync(root, Token);

    public ValueTask DisposeAsync()
    {
        TerseTempSolution.Delete(root);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public Task ARetryToken_WhileTwoTreesOfOneNameAreLoaded_LandsWhereItWasIssuedAndSaysWhere() => ServedAsync(root, 4, async server =>
    {
        await LoadAsync(server, Other);
        var body = Held(await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Class1.Run", ["body"] = "=> 2", ["dryRun"] = true, ["workspace"] = Home }, Token));
        var refused = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = body, ["workspace"] = Other }, Token);
        var named = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = body, ["workspace"] = "Demo" }, Token);
        var text = Held(await server.CallAsync("edit_text", new() { ["path"] = "Demo/Class1.cs", ["oldText"] = "=> 2", ["newText"] = "=> 3", ["dryRun"] = true, ["workspace"] = Home }, Token));
        var unnamed = await server.CallAsync("edit_text", new() { ["retryWith"] = text }, Token);

        Assert.Contains("the held rejection belongs to " + Path.GetDirectoryName(Home) + ", and this call resolved to " + Path.GetDirectoryName(Other), refused, StringComparison.Ordinal);
        Assert.Contains("\nworkspace=" + Home + " - the workspace " + body + " was issued in", named, StringComparison.Ordinal);
        Assert.Contains("\nworkspace=" + Home + " - the workspace " + text + " was issued in", unnamed, StringComparison.Ordinal);
        Assert.Contains("Run() => 3;", await SourceAsync(Home), StringComparison.Ordinal);
        Assert.Contains("Run() => 1;", await SourceAsync(Other), StringComparison.Ordinal);
    });

    [Fact]
    public Task AWorktreeNameTwoSolutionsShare_IsExplainedOnceAcrossTools() => ServedAsync(root, 4, async server =>
    {
        const string Note = "workspace=Demo.slnx (home) - the worktree name matches 2 loaded solutions";
        await LoadAsync(server, Nested);
        var first = await SearchedAsync(server, "home");
        var second = await SearchedAsync(server, "home");
        var listed = await server.CallAsync("find_files", new() { ["glob"] = "Demo/*.cs", ["workspace"] = "home" }, Token);

        Assert.Contains(Note, first, StringComparison.Ordinal);
        Assert.Contains("T:Demo.Class1", second, StringComparison.Ordinal);
        Assert.Contains("Class1.cs", listed, StringComparison.Ordinal);
        Assert.DoesNotContain(Note, second + listed, StringComparison.Ordinal);
    });

    [Fact]
    public Task ANameOfAnEvictedSolution_LoadsItAgainAndSaysSo() => ServedAsync(Directory.CreateDirectory(Path.Combine(root, "elsewhere")).FullName, 2, async server =>
    {
        foreach (var hint in new[] { "Demo", "Demo.slnx", "home", Path.GetDirectoryName(Home)!, Home })
        {
            await LoadAsync(server, First, Second);
            var found = await SearchedAsync(server, hint);

            Assert.Contains("T:Demo.Class1", found, StringComparison.Ordinal);
            Assert.Contains("\nworkspace=Demo.slnx was loaded again - evicted ", found, StringComparison.Ordinal);
            Assert.DoesNotContain("was loaded again", await SearchedAsync(server, hint), StringComparison.Ordinal);
        }

        await LoadAsync(server, Nested, First);
        Assert.Contains("T:Demo.Class1", await SearchedAsync(server, "home"), StringComparison.Ordinal);
        await LoadAsync(server, First, Second);
        await server.CallAsync("write_text", new() { ["path"] = "Demo/New.cs", ["content"] = "namespace Demo;\n\npublic sealed class New;\n", ["force"] = true, ["workspace"] = "Demo.slnx" }, Token);
        Assert.True(File.Exists(Path.Combine(root, "home", "Demo", "New.cs")));
    });

    [Fact]
    public Task AFileListingOfAnEvictedSolution_AnswersFromItsRootWithoutLoadingItAgain() => ServedAsync(Directory.CreateDirectory(Path.Combine(root, "elsewhere")).FullName, 2, async server =>
    {
        await LoadAsync(server, First, Second);
        var listed = await server.CallAsync("find_files", new() { ["glob"] = "Demo/*.cs", ["workspace"] = "Demo" }, Token);
        var searched = await server.CallAsync("search_text", new() { ["query"] = "Run() => 1;", ["workspace"] = "Demo" }, Token);

        Assert.Contains("Class1.cs", listed, StringComparison.Ordinal);
        Assert.Contains("Class1.cs:", searched, StringComparison.Ordinal);
        Assert.DoesNotContain("was loaded again", listed + searched, StringComparison.Ordinal);
        Assert.DoesNotContain("Demo.slnx", await server.CallAsync("list_workspaces", [], Token), StringComparison.Ordinal);
    });

    [Fact]
    public Task ANameSharedByALoadedAndAnEvictedSolution_IsNeverAnsweredFromTheLoadedOne() => ServedAsync(Directory.CreateDirectory(Path.Combine(root, "elsewhere")).FullName, 2, async server =>
    {
        await LoadAsync(server, Other, First);
        var refused = await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Class1.Run", ["body"] = "=> 9", ["workspace"] = "Demo" }, Token);

        Assert.StartsWith("ERROR AmbiguousWorkspace: ", refused, StringComparison.Ordinal);
        Assert.Contains("Demo.slnx (evicted) -> " + Home, refused, StringComparison.Ordinal);
        Assert.Contains(" -> " + Other, refused, StringComparison.Ordinal);
        Assert.Contains("Run() => 1;", await SourceAsync(Other), StringComparison.Ordinal);
        Assert.Contains("was loaded again", await SearchedAsync(server, Home), StringComparison.Ordinal);
    });

    [Fact]
    public Task TheSolutionOfTheServersOwnDirectory_IsEvictedLast() => ServedAsync(Path.GetDirectoryName(Home)!, 2, async server =>
    {
        await LoadAsync(server, First);
        var evicting = await server.CallAsync("load_workspace", new() { ["path"] = Second }, Token);
        var found = await SearchedAsync(server, "Demo");

        Assert.Contains("unloaded " + First, evicting, StringComparison.Ordinal);
        Assert.Contains("T:Demo.Class1", found, StringComparison.Ordinal);
        Assert.DoesNotContain("was loaded again", found, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("write_text", "path=Demo/Class1.cs", "content", "namespace Demo;\n\npublic sealed class Class1\n{\n    public int Run() => 7;\n}\n")]
    [InlineData("edit_text", "path=Demo/Class1.cs", "newText", "=> 7")]
    [InlineData("replace_symbol_body", "symbolId=Class1.Run", "body", "=> 7")]
    [InlineData("replace_symbol", "symbolId=Class1.Run", "declaration", "public int Run() => 7;")]
    [InlineData("add_member", "typeSymbolId=Class1", "declaration", "public int Seven() => 7;")]
    public Task ARefusedWorkspaceName_HoldsThePayloadBehindAToken(string tool, string target, string payload, string text) => ServedAsync(root, 4, async server =>
    {
        var at = target.IndexOf('=', StringComparison.Ordinal);
        Dictionary<string, object?> arguments = new() { [target[..at]] = target[(at + 1)..], [payload] = text, ["workspace"] = "nowhere" };

        if (tool is "edit_text")
            arguments["oldText"] = "=> 1";

        var refused = await server.CallAsync(tool, arguments, Token);
        await server.CallAsync(tool, new() { ["retryWith"] = Held(refused), ["workspace"] = "Demo" }, Token);

        Assert.StartsWith("ERROR WorkspaceNotFound: no loaded workspace matches 'nowhere'", refused, StringComparison.Ordinal);
        Assert.Contains("=> 7;", await SourceAsync(Home), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("rows", "| I0 | old |\n| I1 | shipped |")]
    [InlineData("section", "## Rows\n\n| Id | What |\n|---|---|\n| I1 | open |")]
    public Task AMoveWithoutAClearWorkspace_IsHeldAndLandsFromTheTokenInTheNamedOne(string unit, string moved) => ServedAsync(root, 4, async server =>
    {
        await LoadAsync(server, Other);
        await WrittenAsync(Home, Token);
        await WrittenAsync(Other, Token);
        Dictionary<string, object?> move = new() { ["path"] = "open.md", ["toPath"] = "closed.md" };
        move[unit] = unit is "rows" ? new[] { new Dictionary<string, object?> { ["row"] = "I1", ["newText"] = "| I1 | shipped |" } } : "## Rows";

        var refused = await server.CallAsync("edit_text", move, Token);
        var corrected = await server.CallAsync("edit_text", new() { ["retryWith"] = Held(refused), ["newText"] = "x", ["workspace"] = Home }, Token);
        var landed = await server.CallAsync("edit_text", new() { ["retryWith"] = Held(refused), ["workspace"] = Home }, Token);

        Assert.StartsWith("ERROR AmbiguousWorkspace: ", refused, StringComparison.Ordinal);
        Assert.Contains("which takes no correction", corrected, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("I1", await MarkdownAsync(Home, "open.md", Token), StringComparison.Ordinal);
        Assert.Contains(moved, await MarkdownAsync(Home, "closed.md", Token), StringComparison.Ordinal);
        Assert.Contains("| I1 | open |", await MarkdownAsync(Other, "open.md", Token), StringComparison.Ordinal);
        Assert.DoesNotContain("I1", await MarkdownAsync(Other, "closed.md", Token), StringComparison.Ordinal);
    });

    private static async Task WrittenAsync(string solution, CancellationToken cancellationToken)
    {
        var folder = Path.GetDirectoryName(solution)!;

        await File.WriteAllTextAsync(Path.Combine(folder, "open.md"), "# Open\n\n## Rows\n\n| Id | What |\n|---|---|\n| I1 | open |\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "closed.md"), "# Closed\n\n| Id | What |\n|---|---|\n| I0 | old |\n", cancellationToken);
    }

    private static async Task<string> MarkdownAsync(string solution, string name, CancellationToken cancellationToken) =>
        (await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(solution)!, name), cancellationToken)).ReplaceLineEndings("\n");

    private async Task ServedAsync(string directory, int limit, Func<TerseServerProcess, Task> test)
    {
        var server = await TerseServerProcess.StartAsync(
            directory,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--max-workspaces", limit.ToString(CultureInfo.InvariantCulture), "--workspace", Home],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["TERSE_OFFERS"] = "once" },
            Token);

        try
        {
            await server.CallAsync("workspace_status", [], Token);
            await test(server);
        }
        finally
        {
            await server.StopAsync();
        }
    }

    private static async Task LoadAsync(TerseServerProcess server, params string[] solutions)
    {
        foreach (var solution in solutions)
            Assert.Contains("failures=0", await server.CallAsync("load_workspace", new() { ["path"] = solution }, Token), StringComparison.Ordinal);
    }

    private static Task<string> SearchedAsync(TerseServerProcess server, string workspace) =>
        server.CallAsync("search_symbols", new() { ["query"] = "Class1", ["workspace"] = workspace }, Token);

    private static Task<string> SourceAsync(string solution) =>
        File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(solution)!, "Demo", "Class1.cs"), Token);

    private static string Held(string answer) => TokenLine().Match(answer.Split('\n')[^1]).Groups[1].Value;

    [GeneratedRegex(@"^retryWith=(r\d+)( applies this preview)?$")]
    private static partial Regex TokenLine();
}
