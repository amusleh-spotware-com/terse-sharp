namespace TerseSharp.E2ETests;

[Collection(nameof(ConditionalSolutionCollection))]
public sealed class ConditionalBuildE2ETests(ConditionalServer server) : IClassFixture<ConditionalServer>
{
    internal const string Fixture = "ConditionalSolution";
    private const string Uncompiled = "under an #if this load does not compile";
    private const string LeftOut = "in a file no loaded project compiles";
    private const string Redirected = "changed line(s) reach another member in the Release build: ";
    private const string Moved = "WARNING 1 line(s) reach another member after this edit: ";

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
    public async Task Lookups_OnADefaultLoad_NameTheLineOnlyReleaseCompiles()
    {
        await server.LoadedAsync();

        var quiet = await server.CallAsync("find_usages", new() { ["symbol"] = "Gate.Quiet" });
        var outline = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Conditional.App/Calls.cs" });

        Assert.StartsWith("0 usages in 0 files", quiet, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC 1 line(s) name Quiet " + Uncompiled, quiet, StringComparison.Ordinal);
        Assert.Contains("Calls.cs:7", quiet, StringComparison.Ordinal);
        Assert.Contains("(this outline answers for NET11_0 DEBUG): NotDebug - load_workspace targetFramework= or configuration=", outline, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_ForAMemberOnlyReleaseCompiles_NamesItsLineInsteadOfABareZero()
    {
        await server.LoadedAsync();

        var plain = await server.CallAsync("search_symbols", new() { ["query"] = "NotDebug" });
        var filtered = await server.CallAsync("search_symbols", new() { ["query"] = "Calls.notdebug", ["kind"] = "method", ["path"] = "src/Conditional.App" });
        var batch = await server.CallAsync("search_symbols", new() { ["queries"] = new[] { "Gate", "NotDebug" } });
        var elsewhere = await server.CallAsync("search_symbols", new() { ["query"] = "NotDebug", ["path"] = "src/Conditional.Core" });
        var absent = await server.CallAsync("search_symbols", new() { ["query"] = "NoSuchName" });

        Assert.All([plain, filtered], text => Assert.StartsWith("0 symbols", text, StringComparison.Ordinal));
        Assert.All([plain, filtered, batch], text => Assert.Contains("HEURISTIC 1 line(s) name NotDebug " + Uncompiled, text, StringComparison.Ordinal));
        Assert.All([plain, filtered, batch], text => Assert.Contains("Calls.cs:7 - not searched", text, StringComparison.Ordinal));
        Assert.Contains("T:Conditional.App.Gate", batch, StringComparison.Ordinal);
        Assert.All([elsewhere, absent], text => Assert.DoesNotContain(Uncompiled, text, StringComparison.Ordinal));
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
    [InlineData("Customer.Name", "Title", "Customer.cs:16", "+    public string Printed(Customer customer) => $\"for {customer.Title}\";")]
    [InlineData("Ticket.Number", "Index", "Customer.cs:17", "+    public int Numbered(Ticket ticket) => ticket.Index;")]
    [InlineData("Vault.Secret", "Hidden", "Vault.Release.cs:6", "+    public int Reveal() => Hidden();")]
    public async Task LookupAndRename_OfAMemberOnlyReleaseCodeNamesElsewhere_NameThatLineAndRewriteIt(string symbol, string renamed, string site, string rewritten)
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = symbol });
        var edit = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed, ["dryRun"] = true });

        Assert.Contains("HEURISTIC 1 line(s) name", usages, StringComparison.Ordinal);
        Assert.Contains(site + " - not searched", usages, StringComparison.Ordinal);
        Assert.Contains(rewritten, edit, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, edit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameAndChangeSignature_OnADefaultLoad_RewriteTheCallsOnlyReleaseCompiles()
    {
        await server.LoadedAsync();

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });
        var changed = await server.CallAsync("change_signature", new() { ["symbol"] = "Gate.Quiet", ["parameters"] = "int value, int step", ["arguments"] = "step: 3" });
        var released = await server.CallAsync("build", new() { ["configuration"] = "Release" });

        Assert.Contains("Calls.cs  changedLines=2", renamed, StringComparison.Ordinal);
        Assert.Contains("Calls.cs  changedLines=1", changed, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, renamed + changed, StringComparison.Ordinal);
        Assert.Contains("NotDebug() => Gate.Verify(2) + Gate.Quiet(2, 3);", await server.SourceAsync("Conditional.App", "Calls.cs"), StringComparison.Ordinal);
        Assert.StartsWith("build ok", released, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_OfACallNeitherConfigurationCompiles_RewritesTheReleaseOneAndWarnsForTheOther()
    {
        await server.LoadedAsync();
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.App/Calls.cs", ["oldText"] = "#endif", ["newText"] = "#endif\n#if EXTRA\n    public static int Extra() => Gate.Check(3);\n#endif" });

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });
        var source = await server.SourceAsync("Conditional.App", "Calls.cs");

        Assert.Contains("Calls.cs  changedLines=2", renamed, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Check " + Uncompiled, renamed, StringComparison.Ordinal);
        Assert.Contains("Calls.cs:10", renamed, StringComparison.Ordinal);
        Assert.Contains("NotDebug() => Gate.Verify(2)", source, StringComparison.Ordinal);
        Assert.Contains("Extra() => Gate.Check(3)", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_ToANameTheOtherConfigurationDeclares_LeavesThatCodeAndWarns()
    {
        await server.LoadedAsync();
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.App/Gate.cs", ["oldText"] = "value + 1;", ["newText"] = "value + 1;\n#if !DEBUG\n    public static int Twice(int value) => Check(value);\n    public static int Verify(int value) => 0;\n#endif" });

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });

        Assert.Contains("Calls.cs  changedLines=1", renamed, StringComparison.Ordinal);
        Assert.Contains("WARNING", renamed, StringComparison.Ordinal);
        Assert.Contains("Calls.cs:7", renamed, StringComparison.Ordinal);
        Assert.Contains("Gate.cs:8", renamed, StringComparison.Ordinal);
        Assert.Contains("Twice(int value) => Check(value)", await server.SourceAsync("Conditional.App", "Gate.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WhenAnotherFileOfTheOtherConfigurationDeclaresTheName_LeavesThatCodeAndWarns()
    {
        await server.LoadedAsync();
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.App/Gate.cs", ["edits"] = new[] { new { oldText = "static class", newText = "static partial class" }, new { oldText = "    public static int Check(int value) => value;", newText = "#if DEBUG\n    public static int Check(int value) => value;\n#else\n    public static int Check(int value) => -value;\n#endif" } } });
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.App/Vault.Release.cs", ["oldText"] = "public partial class Vault", ["newText"] = "public static partial class Gate\n{\n    public static int Verify(int value) => 0;\n}\n\npublic partial class Vault" });

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Verify" });
        var source = await server.SourceAsync("Conditional.App", "Gate.cs");

        Assert.Contains("WARNING 2 line(s) name Check " + Uncompiled, renamed, StringComparison.Ordinal);
        Assert.Contains("Gate.cs:8", renamed, StringComparison.Ordinal);
        Assert.Contains("Verify(int value) => value;", source, StringComparison.Ordinal);
        Assert.Contains("Check(int value) => -value;", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("M:Conditional.App.Widget.#ctor(System.Int32)", 3, "Widget.cs  EXACT ref  src 11:32, 17:43, 18:37")]
    [InlineData("M:Conditional.App.Widget.#ctor(System.String)", 1, "Widget.cs  EXACT ref  src 19:37")]
    public async Task Usages_OfAConstructorCalledWithoutItsTypeName_CountEveryWrittenCall(string constructor, int count, string sites)
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = constructor });
        var impact = await server.CallAsync("find_usages", new() { ["symbol"] = constructor, ["impact"] = true });
        var described = await server.CallAsync("get_symbol", new() { ["symbol"] = constructor, ["usages"] = true });
        var deleted = await server.CallAsync("delete_symbol", new() { ["symbol"] = constructor, ["dryRun"] = true });

        Assert.StartsWith(count + " usages in 1 files", usages, StringComparison.Ordinal);
        Assert.Contains(sites, usages, StringComparison.Ordinal);
        Assert.All([impact, described], text => Assert.Contains("usages=" + count + " (test=0)", text, StringComparison.Ordinal));
        Assert.StartsWith("ERROR", deleted, StringComparison.Ordinal);
        Assert.Contains("Widget.cs:", deleted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_OfAType_StillCountsOnlyThePlacesThatNameIt()
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "T:Conditional.App.Widget" });

        Assert.StartsWith("7 usages in 1 files", usages, StringComparison.Ordinal);
        Assert.DoesNotContain("18:37", usages, StringComparison.Ordinal);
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

    [Fact]
    public async Task RenameSymbol_OfACallAConstantOfTheOtherConfigurationRedirects_LeavesItAndRewritesTheOneThatConstantCompiles()
    {
        await server.LoadedAsync();

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Mail.Send", ["newName"] = "Post" });
        var source = await server.SourceAsync("Conditional.App", "Postman.cs");
        var released = await server.CallAsync("build", new() { ["configuration"] = "Release" });

        Assert.Contains("Postman.cs  changedLines=2", renamed, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Send " + Uncompiled, renamed, StringComparison.Ordinal);
        Assert.Contains("Postman.cs:13", renamed, StringComparison.Ordinal);
        Assert.Contains("Aliased() => Sender.Send(2);", source, StringComparison.Ordinal);
        Assert.Contains("Live() => Mail.Post(3);", source, StringComparison.Ordinal);
        Assert.StartsWith("build ok", released, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_OfACallAConstantOfTheOtherConfigurationRedirects_LeavesThatCallAlone()
    {
        await server.LoadedAsync();

        var changed = await server.CallAsync("change_signature", new() { ["symbol"] = "Mail.Send", ["parameters"] = "int count, bool force", ["arguments"] = "force: false" });
        var source = await server.SourceAsync("Conditional.App", "Postman.cs");
        var released = await server.CallAsync("build", new() { ["configuration"] = "Release" });

        Assert.Contains("WARNING 1 line(s) name Send " + Uncompiled, changed, StringComparison.Ordinal);
        Assert.Contains("Aliased() => Sender.Send(2);", source, StringComparison.Ordinal);
        Assert.Contains("Live() => Mail.Send(3, false);", source, StringComparison.Ordinal);
        Assert.StartsWith("build ok", released, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WhenACallOfTheOtherConfigurationWouldReachAnotherMember_LeavesItAndWarns()
    {
        await server.LoadedAsync();

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Layer.Old", ["newName"] = "Fresh" });
        var source = await server.SourceAsync("Conditional.App", "Layers.cs");

        Assert.Contains("Layers.cs  changedLines=2", renamed, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Old " + Uncompiled, renamed, StringComparison.Ordinal);
        Assert.Contains("Layers.cs:19", renamed, StringComparison.Ordinal);
        Assert.Contains("Lower() => new Layer().Fresh();", source, StringComparison.Ordinal);
        Assert.Contains("Higher() => new Upper().Old();", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Route.Slow", "Fast", "Errands.cs:5 Route.Fast(int) instead of Route.Slow(long)")]
    [InlineData("Store.Load", "Fetch", "Errands.cs:7 Spare.Fetch() instead of Spare.Load()")]
    public async Task RenameSymbol_OfACallBothConfigurationsCompile_WarnsWhereReleaseReachesAnotherMember(string symbol, string renamed, string redirected)
    {
        await EvaluatedAsync();

        var preview = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed, ["dryRun"] = true });
        var applied = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed });

        Assert.All([preview, applied], text => Assert.Contains("WARNING 1 " + Redirected + Path.Combine("src", "Conditional.App", redirected) + " - load_workspace configuration=Release", text, StringComparison.Ordinal));
        Assert.Contains("Errands.cs  changedLines=1", applied, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_OfACallBothConfigurationsCompile_WarnsWhereReleaseReachesAnotherOverload()
    {
        await EvaluatedAsync();

        var changed = await server.CallAsync("change_signature", new() { ["symbol"] = "Route.Long", ["parameters"] = "long distance, bool scenic", ["arguments"] = "scenic: false" });

        Assert.Contains("WARNING 1 " + Redirected + Path.Combine("src", "Conditional.App", "Errands.cs:9 Route.Long(int, bool) instead of Route.Long(long)"), changed, StringComparison.Ordinal);
        Assert.DoesNotContain("un" + Redirected, changed, StringComparison.Ordinal);
        Assert.Contains("Haul() => new Route().Long(1, false);", await server.SourceAsync("Conditional.App", "Errands.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Errands.Twice", "Double", "Errands.cs  changedLines=2")]
    [InlineData("Engine.Turn", "Spin", "Split.cs  changedLines=3")]
    [InlineData("T:Conditional.App.Crew", "Team", "Crew.cs  changedLines=3")]
    [InlineData("T:Conditional.App.Seat", "Chair", "Seat.cs  changedLines=1")]
    public async Task RenameSymbol_WhenBothConfigurationsReachTheSameMember_AddsNoWarningAndNoNote(string symbol, string renamed, string changed)
    {
        await EvaluatedAsync();

        var applied = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed });

        Assert.Contains(changed, applied, StringComparison.Ordinal);
        Assert.DoesNotContain("WARNING", applied, StringComparison.Ordinal);
        Assert.DoesNotContain("other configuration", applied, StringComparison.Ordinal);
    }

    private async Task<string> EvaluatedAsync()
    {
        await server.LoadedAsync();

        return await server.CallAsync("rename_symbol", new() { ["symbol"] = "Errands.Twice", ["newName"] = "Doubled", ["dryRun"] = true });
    }

    [Fact]
    public async Task LookupsAndEdits_OfAMemberAFileThisBuildLeavesOutNames_NameItsLine()
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "Crate.Open" });
        var search = await server.CallAsync("search_symbols", new() { ["query"] = "Opened" });
        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Crate.Open", ["newName"] = "Unseal", ["dryRun"] = true });
        var body = await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Crate.Open", ["body"] = "=> value + 1" });
        var site = Path.Combine("src", "Conditional.App", "Crate.Release.cs") + ":5 - ";

        Assert.StartsWith("0 usages in 0 files", usages, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC 1 line(s) name Open " + LeftOut + ": " + site + "not searched", usages, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC 1 line(s) name Opened " + LeftOut + ": " + site + "not searched", search, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Open " + LeftOut + ": " + site + "this edit does not change them", renamed, StringComparison.Ordinal);
        Assert.DoesNotContain(LeftOut, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_InTheBuildThatCompilesTheFileAnotherLeavesOut_CountsItsCallAndAddsNoNote()
    {
        await server.LoadedAsync(configuration: "Release");

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "Crate.Open" });

        Assert.StartsWith("1 usages in 1 files", usages, StringComparison.Ordinal);
        Assert.DoesNotContain(LeftOut, usages, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ledger.Enter", "name Enter " + Uncompiled, "Ledger.Designer.cs:6")]
    [InlineData("Ledger.Total", "name Total " + LeftOut, "Totals.Designer.cs:5")]
    [InlineData("Ledger.Carry", "name Carry " + LeftOut, "Linked.cs:5")]
    [InlineData("P:Conditional.App.Vector.Item(System.Int32)", "may use it through [...] " + Uncompiled, "VectorUses.cs:6")]
    [InlineData("M:Conditional.App.Vector.op_Multiply(Conditional.App.Vector,Conditional.App.Vector)", "may use it through * " + Uncompiled, "VectorUses.cs:7")]
    [InlineData("M:Conditional.App.Vector.#ctor(System.Int32)", "may use it through new(...) " + Uncompiled, "VectorUses.cs:8")]
    public async Task LookupAndDelete_OfAMemberOnlyReleaseUses_NameTheLine(string symbol, string reached, string site)
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = symbol });
        var deleted = await server.CallAsync("delete_symbol", new() { ["symbol"] = symbol, ["dryRun"] = true, ["force"] = true, ["allowErrors"] = true });

        Assert.Contains("HEURISTIC 1 line(s) " + reached, usages, StringComparison.Ordinal);
        Assert.Contains(site + " - not searched", usages, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) " + reached, deleted, StringComparison.Ordinal);
        Assert.Contains(site + " - this edit", deleted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static implicit operator int(Vector vector) => 1;", "M:Conditional.App.Vector.op_Implicit(Conditional.App.Vector)~System.Int32", "a conversion")]
    [InlineData("public void Deconstruct(out int first, out int second) => first = second = 1;", "Vector.Deconstruct", "a deconstruction")]
    public async Task LookupAndDelete_OfAMemberUsedWithoutItsName_SayTheHiddenCodeWasNotSearched(string declaration, string symbol, string construct)
    {
        await server.LoadedAsync();
        await server.CallAsync("edit_text", new() { ["path"] = "src/Conditional.App/Vector.cs", ["oldText"] = "    public int this[", ["newText"] = "    " + declaration + "\n    public int this[" });

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = symbol });
        var deleted = await server.CallAsync("delete_symbol", new() { ["symbol"] = symbol, ["dryRun"] = true });
        var note = "NOTE " + construct + " can use it without writing its name";

        Assert.StartsWith("0 usages in 0 files", usages, StringComparison.Ordinal);
        Assert.All([usages, deleted], text => Assert.Contains(note, text, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Ledger.Idle")]
    [InlineData("M:Conditional.App.Vector.op_Subtraction(Conditional.App.Vector,Conditional.App.Vector)")]
    public async Task LookupAndDelete_OfAMemberNoBuildUses_AddNoNote(string symbol)
    {
        await server.LoadedAsync();

        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = symbol });
        var deleted = await server.CallAsync("delete_symbol", new() { ["symbol"] = symbol, ["dryRun"] = true });

        Assert.StartsWith("0 usages in 0 files", usages, StringComparison.Ordinal);
        Assert.All([usages, deleted], text => Assert.DoesNotContain("line(s)", text, StringComparison.Ordinal));
        Assert.StartsWith("1 files changed", deleted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_OfAMemberGeneratedAndLinkedFilesName_RewritesTheLoadedOneAndWarnsForTheOthers()
    {
        await server.LoadedAsync();

        var entered = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Ledger.Enter", ["newName"] = "Record", ["dryRun"] = true });
        var total = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Ledger.Total", ["newName"] = "Whole", ["dryRun"] = true });
        var carried = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Ledger.Carry", ["newName"] = "Bring", ["dryRun"] = true });

        Assert.Contains("+    public static int Entered() => Ledger.Record(2);", entered, StringComparison.Ordinal);
        Assert.DoesNotContain(Uncompiled, entered, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Total " + LeftOut, total, StringComparison.Ordinal);
        Assert.Contains("WARNING 1 line(s) name Carry " + LeftOut + ": " + Path.Combine("src", "Shared", "Linked.cs") + ":5", carried, StringComparison.Ordinal);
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

    [Fact]
    public async Task RenameSymbol_OfATypeHiddenLinesNeverName_AddsNoWarningAboutTheMembersThatReturnIt()
    {
        await EvaluatedAsync();

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "T:Conditional.App.Vector", ["newName"] = "Arrow", ["dryRun"] = true });

        Assert.Contains("public static Arrow Make() => new Arrow(1);", renamed, StringComparison.Ordinal);
        Assert.DoesNotContain("WARNING", renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_ToANameAnUnchangedReleaseCallUses_NamesTheCallTheRenamedOverloadWins()
    {
        await EvaluatedAsync();

        var trail = Path.Combine("src", "Conditional.Core", "Trail.cs");
        var walks = Path.Combine("src", "Conditional.App", "Walks.cs");

        await server.CallAsync("write_text", new() { ["path"] = trail, ["content"] = "namespace Conditional.Core;\n\npublic class Trail\n{\n    public string Old(int size) => \"int\";\n#if !DEBUG\n    public string Fresh(long size) => \"long\";\n#endif\n}\n" });
        await server.CallAsync("write_text", new() { ["path"] = walks, ["content"] = "using Conditional.Core;\n\nnamespace Conditional.App;\n\npublic static class Walks\n{\n#if !DEBUG\n    public static string Short() => new Trail().Fresh(5);\n    public static string Wide() => new Trail().Fresh(5L);\n#endif\n}\n" });

        try
        {
            var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Trail.Old", ["newName"] = "Fresh", ["dryRun"] = true });

            Assert.Contains("WARNING 1 un" + Redirected + walks + ":8 Trail.Fresh(int) instead of Trail.Fresh(long) - load_workspace configuration=Release", renamed, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = walks, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = trail, ["delete"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData("Route.Fast", "Slow", "Errands.cs:5 Route.Slow(int) instead of Route.Slow(long)")]
    [InlineData("Route.Slow", "Fast", "Errands.cs:5 Route.Fast(int) instead of Route.Slow(long)")]
    public async Task RenameSymbol_WhenACallOfTheLoadedBuildReachesAnotherOverload_NamesTheLine(string symbol, string renamed, string redirected)
    {
        await server.LoadedAsync(configuration: "Release");

        var preview = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed, ["dryRun"] = true });
        var applied = await server.CallAsync("rename_symbol", new() { ["symbol"] = symbol, ["newName"] = renamed });

        Assert.All([preview, applied], text => Assert.Contains(Moved + Path.Combine("src", "Conditional.App", redirected), text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ChangeSignature_WhenARewrittenCallOfTheLoadedBuildReachesAnotherOverload_NamesTheLine()
    {
        await server.LoadedAsync(configuration: "Release");

        var changed = await server.CallAsync("change_signature", new() { ["symbol"] = "Route.Long(long)", ["parameters"] = "long distance, bool scenic", ["arguments"] = "scenic: false" });

        Assert.Contains(Moved + Path.Combine("src", "Conditional.App", "Errands.cs:9 Route.Long(int, bool) instead of Route.Long(long)"), changed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WhenAnUnchangedCallOfADependentReachesTheRenamedOverload_NamesThatLineOnce()
    {
        await EvaluatedAsync();

        var track = Path.Combine("src", "Conditional.Core", "Track.cs");
        var old = Path.Combine("src", "Conditional.Core", "Track.Old.cs");
        var hikes = Path.Combine("src", "Conditional.App", "Hikes.cs");

        await server.CallAsync("write_text", new() { ["path"] = track, ["content"] = "namespace Conditional.Core;\n\npublic partial class Track\n{\n    public string Fresh(long size) => \"long\";\n}\n" });
        await server.CallAsync("write_text", new() { ["path"] = old, ["content"] = "namespace Conditional.Core;\n\npublic partial class Track\n{\n    public string Old(int size) => \"int\";\n}\n" });
        await server.CallAsync("write_text", new() { ["path"] = hikes, ["content"] = "using Conditional.Core;\n\nnamespace Conditional.App;\n\npublic static class Hikes\n{\n    public static string Short() => new Track().Fresh(5);\n    public static string Wide() => new Track().Fresh(5L);\n}\n" });

        try
        {
            var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Track.Old", ["newName"] = "Fresh", ["dryRun"] = true });

            Assert.Contains(Moved + hikes + ":7 Track.Fresh(int) instead of Track.Fresh(long)", renamed, StringComparison.Ordinal);
            Assert.Equal(1, renamed.AsSpan().Count("reach another member"));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = hikes, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = old, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = track, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task RenameSymbol_ToANameAnotherTypeDeclares_AddsNoWarningWhenEveryCallKeepsItsMember()
    {
        await server.LoadedAsync();

        var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "Gate.Check", ["newName"] = "Twice", ["dryRun"] = true });

        Assert.Contains("+    public static int Twice(int value) => value;", renamed, StringComparison.Ordinal);
        Assert.DoesNotContain("reach another member", renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WithItsFile_DoesNotTakeTheMovedDeclarationForAnotherMember()
    {
        await server.LoadedAsync();

        try
        {
            var renamed = await server.CallAsync("rename_symbol", new() { ["symbol"] = "T:Conditional.App.Crew", ["newName"] = "Team", ["renameFile"] = true });

            Assert.Contains("Team.cs", renamed, StringComparison.Ordinal);
            Assert.DoesNotContain("did not rename the file", renamed, StringComparison.Ordinal);
            Assert.DoesNotContain("reach another member", renamed, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "src/Conditional.App/Team.cs", ["delete"] = true, ["force"] = true });
        }
    }
}
