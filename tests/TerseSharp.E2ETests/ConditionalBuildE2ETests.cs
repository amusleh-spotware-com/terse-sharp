namespace TerseSharp.E2ETests;

[Collection(nameof(ConditionalSolutionCollection))]
public sealed class ConditionalBuildE2ETests(ConditionalServer server) : IClassFixture<ConditionalServer>
{
    internal const string Fixture = "ConditionalSolution";
    private const string Uncompiled = "under an #if this load does not compile";

    [Theory]
    [InlineData("IWorker", "T:Conditional.App.Worker")]
    [InlineData("IWorker.Run", "M:Conditional.App.Worker.Run(System.Int32)~System.Int32")]
    [InlineData("Job", "T:Conditional.App.Import")]
    [InlineData("Job.Start", "M:Conditional.App.Import.Start~System.Int32")]
    public async Task FindImplementations_WhenTheDeclaringProjectListsAnotherFrameworkFirst_FindsTheImplementationOnce(string symbol, string implementation)
    {
        await server.LoadedAsync();

        var text = await server.CallAsync("find_implementations", new() { ["symbol"] = symbol });

        Assert.StartsWith("1 implementations", text, StringComparison.Ordinal);
        Assert.Contains(implementation, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolUsagesAndImpact_OverAMultiTargetedProject_CountWhatFindUsagesCounts()
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "Engine" });
        var impact = await server.CallAsync("find_usages", new() { ["symbol"] = "Engine", ["impact"] = true });
        var explored = await server.CallAsync("get_symbol", new() { ["symbol"] = "IWorker", ["usages"] = true });

        Assert.StartsWith("3 usages in 1 files", usages, StringComparison.Ordinal);
        Assert.Contains("usages=3 (test=0) files=1", impact, StringComparison.Ordinal);
        Assert.Contains("Split.cs  EXACT src 3 usage(s)", impact, StringComparison.Ordinal);
        Assert.Contains("projects that would recompile: 3 (Conditional.App, Conditional.Core(net11.0), Conditional.Core(netstandard2.0))", impact, StringComparison.Ordinal);
        Assert.Contains("usages=1 (test=0) files=1 implementations=1", explored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_OverAFileSplitByFramework_PreviewsAndAppliesEveryBranch()
    {
        await server.LoadedAsync();

        var preview = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Engine.Turn", ["newName"] = "Spin", ["dryRun"] = true });
        var applied = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Engine.Turn", ["newName"] = "Spin" });

        Assert.Contains("+    public static int Old(Engine engine) => engine.Spin(48);", preview, StringComparison.Ordinal);
        Assert.Contains("+    public static int New(Engine engine) => engine.Spin(10);", preview, StringComparison.Ordinal);
        Assert.Contains("changedLines=3", preview, StringComparison.Ordinal);
        Assert.Contains("Split.cs  changedLines=3", applied, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, preview + applied, StringComparison.Ordinal);
        Assert.DoesNotContain("Turn", await server.SourceAsync("Conditional.Core", "Split.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_ASecondTimeInTheSameFile_KeepsWhatTheFirstRenameWroteInEveryBranch()
    {
        await server.LoadedAsync();
        await server.CallAsync("rename_symbol", new() { ["symbol"] = "Engine.Turn", ["newName"] = "Spin" });

        var second = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Split.Both", ["newName"] = "Each" });
        var source = await server.SourceAsync("Conditional.Core", "Split.cs");

        Assert.Contains("Split.cs  changedLines=1", second, StringComparison.Ordinal);
        Assert.Contains("Old(Engine engine) => engine.Spin(48)", source, StringComparison.Ordinal);
        Assert.Contains("New(Engine engine) => engine.Spin(10)", source, StringComparison.Ordinal);
        Assert.Contains("Each(Engine engine) => engine.Spin(1) + engine.Spin(2)", source, StringComparison.Ordinal);
        Assert.StartsWith("build ok", await server.CallAsync("build", []), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("#if NETSTANDARD2_0")]
    [InlineData("#if !NETSTANDARD2_0")]
    public async Task ReplaceSymbolBody_WithCodeEitherFrameworkCannotCompile_IsRolledBack(string condition)
    {
        await server.LoadedAsync();

        var text = await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Engine.Turn", ["body"] = "{\n" + condition + "\n        return count;\n#else\n        return \"text\";\n#endif\n    }" });

        Assert.Contains("CS0029", text, StringComparison.Ordinal);
        Assert.Contains("Turn(int count) => count;", await server.SourceAsync("Conditional.Core", "Engine.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookupsAndEdits_OnAOneFrameworkLoad_NameTheLineTheOtherFrameworkCompiles()
    {
        await server.LoadedAsync(targetFramework: "net11.0");

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "Engine.Turn" });
        var preview = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Engine.Turn", ["newName"] = "Spin", ["dryRun"] = true });
        var changed = await server.CallAsync("change_signature", new() { ["symbol"] = "Engine.Turn", ["parameters"] = "int count, bool force", ["arguments"] = "force: false" });

        Assert.StartsWith("3 usages in 1 files", usages, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC 1 line(s) name Turn " + Uncompiled + " (loaded: NET11_0 DEBUG): " + Path.Combine("src", "Conditional.Core", "Split.cs") + ":6 - not searched", usages, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Turn " + Uncompiled, preview, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Turn " + Uncompiled, changed, StringComparison.Ordinal);
        Assert.Contains("Split.cs:6", changed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LookupsAndRename_OnADefaultLoad_NameTheLineOnlyReleaseCompiles()
    {
        await server.LoadedAsync();

        var quiet = await server.CallAsync("find_usages", new() { ["symbol"] = "Gate.Quiet" });
        var outline = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Conditional.App/Calls.cs" });
        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });

        Assert.StartsWith("0 usages in 0 files", quiet, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC 1 line(s) name Quiet " + Uncompiled, quiet, StringComparison.Ordinal);
        Assert.Contains("Calls.cs:7", quiet, StringComparison.Ordinal);
        Assert.Contains("(this outline answers for NET11_0 DEBUG): NotDebug - load_workspace targetFramework= or configuration=", outline, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Check " + Uncompiled, renamed, StringComparison.Ordinal);
        Assert.Contains("Calls.cs:7", renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_OfAMemberAnInactiveLineNames_WarnsOnlyWhenItsSignatureChanges()
    {
        await server.LoadedAsync();

        var body = await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Gate.Quiet", ["body"] = "=> value + 2" });
        var signature = await server.CallAsync("replace_symbol", new() { ["symbolId"] = "Gate.Quiet", ["declaration"] = "public static int Quiet(int value, int step) => value + step;" });

        Assert.Contains("Gate.cs  changedLines=1", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, body, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Quiet " + Uncompiled, signature, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Customer.Name", "Title", "Customer.cs:16")]
    [InlineData("Ticket.Number", "Index", "Customer.cs:17")]
    [InlineData("Vault.Secret", "Hidden", "Vault.Release.cs:6")]
    public async Task LookupAndRename_OfAMemberOnlyReleaseCodeNamesElsewhere_BothNameThatLine(string symbol, string renamed, string site)
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = symbol });
        var edit = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed, ["dryRun"] = true });

        Assert.Contains("HEURISTIC 1 line(s) name", usages, StringComparison.Ordinal);
        Assert.Contains(site + " - not searched", usages, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name", edit, StringComparison.Ordinal);
        Assert.Contains(site, edit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cleanup_OfAUsingOneFrameworkNeeds_KeepsItAndStillRemovesTheOneNoneNeeds()
    {
        await server.LoadedAsync();
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.Core/Split.cs", ["edits"] = new[] { new { oldText = "namespace Conditional.Core;", newText = "using System.IO;\nusing System.Text;\n\nnamespace Conditional.Core;" }, new { oldText = "engine.Turn(10);", newText = "engine.Turn(new StringBuilder().Length);" } } });

        var text = await server.CallAsync("cleanup", new() { ["path"] = "src/Conditional.Core/Split.cs" });
        var source = await server.SourceAsync("Conditional.Core", "Split.cs");

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("using System.Text;", source, StringComparison.Ordinal);
        Assert.DoesNotContain("using System.IO;", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_WithAConfiguration_AnswersForTheCodeThatConfigurationCompilesAndKeepsItAcrossAReloadAndABuild()
    {
        var loaded = await server.LoadedAsync(configuration: "Release");
        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "Gate.Quiet" });
        var reloaded = await server.CallAsync("load_workspace", new() { ["path"] = server.SolutionPath, ["reload"] = true });
        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });

        Assert.Contains("configuration=Release", loaded, StringComparison.Ordinal);
        Assert.StartsWith("1 usages in 1 files", usages, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, usages, StringComparison.Ordinal);
        Assert.Contains("configuration=Release", reloaded, StringComparison.Ordinal);
        Assert.Contains("Calls.cs  changedLines=2", renamed, StringComparison.Ordinal);
        Assert.DoesNotContain("Check", await server.SourceAsync("Conditional.App", "Calls.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Conditional.App/Gatee.cs")]
    [InlineData("src/Nope")]
    public async Task GetDiagnostics_ForAPathThatNamesNoDocument_IsRefusedNamingIt(string path)
    {
        await server.LoadedAsync();

        var refused = await server.CallAsync("get_diagnostics", new() { ["path"] = path });
        var answered = await server.CallAsync("get_diagnostics", new() { ["path"] = "src/Conditional.App/Gate.cs" });

        Assert.StartsWith("ERROR DocumentNotFound: '" + path + "'", refused, StringComparison.Ordinal);
        Assert.StartsWith("0 diagnostics", answered, StringComparison.Ordinal);
    }
}
