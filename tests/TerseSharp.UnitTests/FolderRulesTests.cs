using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class FolderRulesTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("terse-folder-rules-");

    public FolderRulesTests()
    {
        Directory.CreateDirectory(Path.Combine(Repository, ".git"));
        Directory.CreateDirectory(Path.Combine(Repository, "UnitTests", "Foo"));
        Directory.CreateDirectory(Home);
        File.WriteAllText(Path.Combine(Repository, "CLAUDE.md"), "ROOT RULES");
        File.WriteAllText(Path.Combine(Repository, "UnitTests", "CLAUDE.md"), "UNIT RULES");
        File.WriteAllText(FooRules, "FOO RULES");
        File.WriteAllText(Path.Combine(Repository, "UnitTests", "Foo", "BarTests.cs"), "class BarTests;");
    }

    private string Repository => Path.Combine(sandbox.FullName, "repo");

    private string Home => Path.Combine(sandbox.FullName, "home");

    private string FooRules => Path.Combine(Repository, "UnitTests", "Foo", "CLAUDE.md");

    [Fact]
    public async Task PostToolUse_ForATerseReadBelowNestedRules_InjectsEachFolderOnceOutermostFirst()
    {
        var first = Context(await HookAsync(Read()));
        var second = await HookAsync(Read());

        Assert.InRange(first.IndexOf("UNIT RULES", StringComparison.Ordinal), 0, first.IndexOf("FOO RULES", StringComparison.Ordinal) - 1);
        Assert.DoesNotContain("ROOT RULES", first, StringComparison.Ordinal);
        Assert.Null(second);
    }

    [Fact]
    public async Task PostToolUse_ForAPathOnlyTheResponseNames_InjectsItsFolderRules()
    {
        var call = Call("PostToolUse", "mcp__terse-sharp__get_symbol_source", new() { ["symbolId"] = "BarTests" });
        call["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "1 symbols\nUnitTests\\Foo\\BarTests.cs:1-1\nclass BarTests;" });

        Assert.Contains("FOO RULES", Context(await HookAsync(call)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAPathAStatusAnswerOnlyQuotes_InjectsNothing()
    {
        var call = Call("PostToolUse", "mcp__terse-sharp__workspace_status", new() { ["verbose"] = true });
        call["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "MSBUILD Msbuild failed when processing the file 'UnitTests\\Foo\\Foo.csproj' with message: Package X has a known vulnerability" });

        Assert.Null(await HookAsync(call));
    }

    [Fact]
    public async Task PostToolUse_ForAReadOfAFileWhoseTextNamesAnotherFolder_InjectsNothingForThatFolder()
    {
        var call = Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "notes.md", ["lines"] = "1-3" });
        call["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "3 lines\nUnitTests/Foo/BarTests.cs:12 is where the fixture lives\nsee UnitTests/Foo/BarTests.cs" });

        Assert.Null(await HookAsync(call));
    }

    [Theory]
    [InlineData("Read")]
    [InlineData("mcp__other-server__read_text")]
    public async Task PostToolUse_ForAToolThatIsNotTerse_InjectsNothing(string tool) =>
        Assert.Null(await HookAsync(Call("PostToolUse", tool, new() { ["path"] = "UnitTests/Foo/BarTests.cs" })));

    [Fact]
    public async Task PreToolUse_ForATerseWriteBelowUnseenRules_DeniesOnceWithTheRules()
    {
        var first = await HookAsync(Write());
        await EndBatchAsync();
        var second = await HookAsync(Write());

        Assert.Equal("deny", first!["permissionDecision"]!.GetValue<string>());
        Assert.Contains("FOO RULES", first["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(second);
    }

    [Fact]
    public async Task PreToolUse_ForATerseRead_NeverDenies() =>
        Assert.Null(await HookAsync(Call("PreToolUse", "mcp__terse-sharp__get_file_outline", new() { ["path"] = "UnitTests/Foo/BarTests.cs" })));

    [Fact]
    public async Task PreToolUse_ForAWriteBelowRulesAReadAlreadyShowed_AllowsIt()
    {
        await HookAsync(Read());
        await EndBatchAsync();

        Assert.Null(await HookAsync(Write()));
    }

    [Fact]
    public async Task SessionStart_AfterACompaction_ForgetsWhatTheSessionWasShown()
    {
        await HookAsync(Read());
        Assert.Null(await HookAsync(Read()));
        await HookAsync(new JsonObject { ["hook_event_name"] = "SessionStart", ["source"] = "compact" });

        Assert.Contains("FOO RULES", Context(await HookAsync(Read())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForASessionStartedBelowTheRepositoryRoot_SkipsTheRulesClaudeCodeAlreadyLoaded()
    {
        var read = Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "Foo/BarTests.cs" });
        read["cwd"] = Path.Combine(Repository, "UnitTests");

        var context = Context(await HookAsync(read));

        Assert.Contains("FOO RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForANamedSiblingWorktree_InjectsItsRulesRatherThanTheSessionDirectorys()
    {
        var worktree = Path.Combine(sandbox.FullName, "repo-wt");
        Directory.CreateDirectory(Path.Combine(worktree, ".git"));
        Directory.CreateDirectory(Path.Combine(worktree, "UnitTests", "Foo"));
        await File.WriteAllTextAsync(Path.Combine(worktree, "UnitTests", "CLAUDE.md"), "WORKTREE RULES", TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs", ["workspace"] = "repo-wt" })));

        Assert.Contains("WORKTREE RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForRulesOverTheHookBudget_NamesTheFileToReadInsteadOfInliningIt()
    {
        var oversized = new string('x', FolderRules.ContextLimit + 1);
        await File.WriteAllTextAsync(FooRules, oversized, TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Read()));

        Assert.Contains("UNIT RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain(oversized, context, StringComparison.Ordinal);
        Assert.Contains("read_text path=\"" + FooRules + "\" verbose=true", context, StringComparison.Ordinal);
        Assert.Contains("MUST read", context, StringComparison.Ordinal);
        Assert.InRange(context.Length, 1, FolderRules.ContextLimit);
    }

    [Fact]
    public async Task PostToolUse_ForRulesOverTheHookBudget_InlinesTheirHeadingsAndBindingLinesBesideThePointer()
    {
        var filler = string.Concat(Enumerable.Repeat("Background prose that states no rule at all.\n", FolderRules.ContextLimit / 40));
        var rules = "# Unit tests\n\n" + filler + "## Asserts\n- Never use FluentAssertions in new tests.\n- Tests MUST assert values.\n" + filler;
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Read()));

        Assert.Contains("# Unit tests", context, StringComparison.Ordinal);
        Assert.Contains("## Asserts", context, StringComparison.Ordinal);
        Assert.Contains("- Never use FluentAssertions in new tests.", context, StringComparison.Ordinal);
        Assert.Contains("- Tests MUST assert values.", context, StringComparison.Ordinal);
        Assert.DoesNotContain("Background prose", context, StringComparison.Ordinal);
        Assert.Contains("read_text path=\"" + FooRules + "\" verbose=true", context, StringComparison.Ordinal);
        Assert.InRange(context.Length, 1, FolderRules.ContextLimit);
    }

    [Fact]
    public async Task RunAsync_WhenTheLedgerCannotBeWritten_StillInjectsTheRules()
    {
        await File.WriteAllTextAsync(Path.Combine(Home, ".terse"), "a file where the ledger directory belongs", TestContext.Current.CancellationToken);

        Assert.Contains("FOO RULES", Context(await HookAsync(Read())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_WhenTheLedgerCannotBeWritten_FailsOpenInsteadOfDenyingEveryRetry()
    {
        await File.WriteAllTextAsync(Path.Combine(Home, ".terse"), "a file where the ledger directory belongs", TestContext.Current.CancellationToken);

        Assert.Null(await HookAsync(Write()));
        Assert.Null(await HookAsync(Write()));
    }

    [Fact]
    public async Task PostToolUse_ForParallelCallsBelowTheSameRules_InjectsThemExactlyOnce()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => HookAsync(Read())));
        var injected = answers.OfType<JsonObject>().Select(Context).ToArray();

        Assert.Single(injected, context => context.Contains("UNIT RULES", StringComparison.Ordinal));
        Assert.Single(injected, context => context.Contains("FOO RULES", StringComparison.Ordinal));
    }

    [Fact]
    public void Claim_AfterAParallelCallWonTheOutermostRule_ClaimsNothingSoNoAnswerCarriesHalfTheRules()
    {
        var outer = Path.Combine(Repository, "UnitTests", "CLAUDE.md");
        var inner = Path.Combine(Repository, "UnitTests", "Foo", "CLAUDE.md");

        var won = new FolderRuleLedger(Home, "split").Claim([outer], showUnrecorded: true);
        var lost = new FolderRuleLedger(Home, "split").Claim([outer, inner], showUnrecorded: true);
        var later = new FolderRuleLedger(Home, "split").Claim([inner], showUnrecorded: true);

        Assert.Equal([outer], won);
        Assert.Empty(lost);
        Assert.Equal([inner], later);
    }

    [Fact]
    public async Task PreToolUse_ForParallelWritesBelowUnseenRules_DeniesWithTheRulesAndNeverWithoutThem()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => HookAsync(Write())));
        await EndBatchAsync();

        Assert.All(answers, answer => Assert.Equal("deny", answer?["permissionDecision"]?.GetValue<string>()));
        Assert.All(answers, answer => Assert.Contains("FOO RULES", answer!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal));
        Assert.Null(await HookAsync(Write()));
    }

    [Fact]
    public async Task PostToolUse_ForASolutionInASubfolderOfTheSession_ResolvesPathsAgainstTheSolutionRoot()
    {
        Directory.CreateDirectory(Path.Combine(Repository, "src", "Tests", "Unit"));
        await File.WriteAllTextAsync(Path.Combine(Repository, "src", "App.slnx"), "<Solution />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Repository, "src", "Tests", "CLAUDE.md"), "SRC TEST RULES", TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "Tests/Unit/OrderTests.cs" })));

        Assert.Contains("SRC TEST RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAnAgentWorktreeNamedAsTheWorkspace_InjectsThatWorktreesRules()
    {
        var worktree = Path.Combine(Repository, ".claude", "worktrees", "agent-x");
        Directory.CreateDirectory(Path.Combine(worktree, "UnitTests", "Foo"));
        await File.WriteAllTextAsync(Path.Combine(worktree, ".git"), "gitdir: elsewhere", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(worktree, "UnitTests", "CLAUDE.md"), "AGENT RULES", TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs", ["workspace"] = "agent-x" })));

        Assert.Contains("AGENT RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAWorkspaceNamedLikeTheSessionsOwnSolution_IgnoresTheSiblingCheckoutOfThatName()
    {
        var mainCheckout = Path.Combine(sandbox.FullName, "App");
        Directory.CreateDirectory(Path.Combine(mainCheckout, ".git"));
        Directory.CreateDirectory(Path.Combine(mainCheckout, "UnitTests", "Foo"));
        await File.WriteAllTextAsync(Path.Combine(mainCheckout, "UnitTests", "CLAUDE.md"), "MAIN CHECKOUT RULES", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Repository, "App.slnx"), "<Solution />", TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs", ["workspace"] = "App" })));

        Assert.Contains("UNIT RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain("MAIN CHECKOUT RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_WhenAStaleSessionCannotBePruned_StillRecordsWhatThisSessionWasShown()
    {
        var stale = Directory.CreateDirectory(Path.Combine(Home, ".terse", "folder-rules", "stale-session"));
        await using var held = new FileStream(Path.Combine(stale.FullName, "held"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stale.LastWriteTimeUtc = DateTime.UtcNow.AddDays(-30);

        await HookAsync(Read());

        Assert.Null(await HookAsync(Read()));
    }

    [Fact]
    public async Task PostToolUse_ForAFileBesideTheSessionDirectory_SkipsTheRulesOfTheFoldersAboveTheSession()
    {
        Directory.CreateDirectory(Path.Combine(Repository, "UnitTests", "Other"));
        await File.WriteAllTextAsync(Path.Combine(Repository, "UnitTests", "Other", "CLAUDE.md"), "OTHER RULES", TestContext.Current.CancellationToken);
        var read = Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = Path.Combine(Repository, "UnitTests", "Other", "X.cs") });
        read["cwd"] = Path.Combine(Repository, "UnitTests", "Foo");

        var context = Context(await HookAsync(read));

        Assert.Contains("OTHER RULES", context, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAnotherRepositoryNamedOnlyInTheResponse_InjectsNothing()
    {
        var foreign = Path.Combine(sandbox.FullName, "foreign");
        Directory.CreateDirectory(Path.Combine(foreign, ".git"));
        Directory.CreateDirectory(Path.Combine(foreign, "sub"));
        await File.WriteAllTextAsync(Path.Combine(foreign, "sub", "CLAUDE.md"), "FOREIGN RULES", TestContext.Current.CancellationToken);
        var call = Call("PostToolUse", "mcp__terse-sharp__search_text", new() { ["query"] = "x" });
        call["tool_response"] = "1 match\n" + Path.Combine(foreign, "sub", "x.cs") + ":1  x";

        Assert.Null(await HookAsync(call));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"hook_event_name":"PostToolUse","tool_name":"mcp__terse-sharp__read_text"}""")]
    public async Task RunAsync_ForAPayloadItCannotRead_WritesNothingAndExitsZero(string payload)
    {
        using var output = new StringWriter();

        Assert.Equal(0, await FolderRules.RunAsync(new StringReader(payload), output, Home, TestContext.Current.CancellationToken));
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void Writers_AreTheEditToolsThatNameAPath_AndNoPathlessSymbolReadBuildOrFormatTool()
    {
        string[] writers = ["write_text", "edit_text", "add_member", "replace_symbol", "replace_symbol_body", "resx_set", "xaml_set_property", "razor_set_attribute"];
        string[] others = ["read_text", "get_file_outline", "build", "run_tests", "delete_symbol", "rename_symbol", "format", "cleanup", "gate"];

        Assert.All(writers, tool => Assert.Contains(tool, FolderRules.Writers));
        Assert.All(others, tool => Assert.DoesNotContain(tool, FolderRules.Writers));
    }

    public void Dispose() => sandbox.Delete(recursive: true);

    private static JsonObject Read() => Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs" });

    private static JsonObject Write() =>
        Call("PreToolUse", "mcp__terse-sharp__resx_set", new() { ["path"] = "UnitTests/Foo/NewTests.cs", ["key"] = "Title", ["value"] = "Title" });

    private static JsonObject Call(string hookEvent, string tool, JsonObject input) => new()
    {
        ["hook_event_name"] = hookEvent,
        ["tool_name"] = tool,
        ["tool_input"] = input,
    };

    private static string Context(JsonObject? output) => output!["additionalContext"]!.GetValue<string>();

    private async Task<JsonObject?> HookAsync(JsonObject payload)
    {
        payload["session_id"] ??= "s1";
        payload["cwd"] ??= Repository;
        using var output = new StringWriter();

        Assert.Equal(0, await FolderRules.RunAsync(new StringReader(payload.ToJsonString()), output, Home, TestContext.Current.CancellationToken));

        var text = output.ToString().Trim();

        return text.Length is 0 ? null : JsonNode.Parse(text)!["hookSpecificOutput"]!.AsObject();
    }

    [Fact]
    public async Task PreToolUse_ForADryRunWriteBelowUnseenRules_AllowsItAndTheRealWriteIsStillDenied()
    {
        var dryRun = Write();
        dryRun["tool_input"]!["dryRun"] = true;

        Assert.Null(await HookAsync(dryRun));
        Assert.Equal("deny", (await HookAsync(Write()))!["permissionDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task PostToolUse_WhenOneStaleSessionIsLocked_StillPrunesTheOtherStaleSessions()
    {
        var root = Path.Combine(Home, ".terse", "folder-rules");
        var locked = Directory.CreateDirectory(Path.Combine(root, "a-locked-session"));
        var unlocked = Directory.CreateDirectory(Path.Combine(root, "z-stale-session"));
        await using var held = new FileStream(Path.Combine(locked.FullName, "held"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        locked.LastWriteTimeUtc = DateTime.UtcNow.AddDays(-30);
        unlocked.LastWriteTimeUtc = DateTime.UtcNow.AddDays(-30);

        await HookAsync(Read());

        Assert.False(Directory.Exists(unlocked.FullName));
    }

    [Theory]
    [InlineData("UnitTests/Foo")]
    [InlineData("UnitTests/Foo/")]
    public async Task PostToolUse_ForADirectoryPath_InjectsThatDirectorysOwnRulesOnce(string path)
    {
        var context = Context(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__analyze", new() { ["path"] = path })));

        Assert.Contains("UNIT RULES", context, StringComparison.Ordinal);
        Assert.Contains("FOO RULES", context, StringComparison.Ordinal);
        Assert.Equal(context.IndexOf("FOO RULES", StringComparison.Ordinal), context.LastIndexOf("FOO RULES", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_WhenTheAnswerCannotBeWritten_ReleasesItsRulesSoTheNextCallCarriesThem()
    {
        var read = Read();
        read["session_id"] = "s1";
        read["cwd"] = Repository;
        using var broken = new BrokenWriter();

        Assert.Equal(0, await FolderRules.RunAsync(new StringReader(read.ToJsonString()), broken, Home, TestContext.Current.CancellationToken));
        Assert.Contains("FOO RULES", Context(await HookAsync(Read())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForASubagentOfASessionThatSawTheRules_InjectsThemIntoTheSubagent()
    {
        await HookAsync(Read());
        var subagent = Read();
        subagent["agent_id"] = "agent-1";

        Assert.Contains("FOO RULES", Context(await HookAsync(subagent)), StringComparison.Ordinal);
        Assert.Null(await HookAsync(Read()));
    }

    private sealed class BrokenWriter : StringWriter
    {
        public override Task WriteLineAsync(string? value) => Task.FromException(new IOException("The pipe is being closed."));
    }

    [Fact]
    public async Task PreToolUse_ForASiblingWriteWhoseHookStartsAfterTheDenial_DeniesItWithTheRulesUntilTheBatchEnds()
    {
        var first = await HookAsync(Write());
        var sibling = await HookAsync(Write());
        await EndBatchAsync();
        var retry = await HookAsync(Write());

        Assert.Equal("deny", first!["permissionDecision"]!.GetValue<string>());
        Assert.Equal("deny", sibling!["permissionDecision"]!.GetValue<string>());
        Assert.Contains("FOO RULES", sibling["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(retry);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteSiblingOfTheReadThatInjectedTheRules_DeniesItWithTheRulesUntilTheBatchEnds()
    {
        var injected = Context(await HookAsync(Read()));
        var sibling = await HookAsync(Write());
        await EndBatchAsync();
        var next = await HookAsync(Write());

        Assert.Contains("FOO RULES", injected, StringComparison.Ordinal);
        Assert.Equal("deny", sibling?["permissionDecision"]?.GetValue<string>());
        Assert.Contains("FOO RULES", sibling!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(next);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteSiblingOfAReadTextOfItsRuleFile_DeniesItWithTheRulesUntilTheBatchEnds()
    {
        var read = Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = Path.Combine(Repository, "UnitTests", "CLAUDE.md"), ["verbose"] = true });

        await HookAsync(read);
        var sibling = await HookAsync(WriteBesideUnitRules());
        await EndBatchAsync();
        var next = await HookAsync(WriteBesideUnitRules());

        Assert.Equal("deny", sibling?["permissionDecision"]?.GetValue<string>());
        Assert.Contains("UNIT RULES", sibling!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(next);
    }

    private static JsonObject WriteBesideUnitRules() =>
        Call("PreToolUse", "mcp__terse-sharp__resx_set", new() { ["path"] = "UnitTests/NewTests.cs", ["key"] = "Title", ["value"] = "Title" });

    [Fact]
    public async Task PostToolUse_ForASiblingThatClaimsTheInnerRuleWhileAnotherCallHoldsTheOuter_InjectsEachRuleOnceAcrossTheTwo()
    {
        var outer = Path.Combine(Repository, "UnitTests", "CLAUDE.md");

        var holder = new FolderRuleLedger(Home, "s1").Claim([outer], showUnrecorded: true, hold: true);
        var sibling = Context(await HookAsync(Read()));
        var rest = new FolderRuleLedger(Home, "s1").Claim([FooRules], showUnrecorded: true, hold: true);

        Assert.Equal([outer], holder);
        Assert.Contains("FOO RULES", sibling, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", sibling, StringComparison.Ordinal);
        Assert.Empty(rest);
    }

    [Fact]
    public async Task PostToolBatch_OfAnotherSession_KeepsThisSessionsSiblingWritesDenied()
    {
        await HookAsync(Write());
        await EndBatchAsync("s2");

        Assert.Equal("deny", (await HookAsync(Write()))!["permissionDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task PreToolUse_WhenTheBatchEndNeverArrives_StopsHoldingTheRulesAfterTheUnsettledLimit()
    {
        var first = await HookAsync(Write());
        var held = Directory.GetFiles(Path.Combine(Home, ".terse", FolderRuleLedger.DirectoryName, "s1"), FolderRuleLedger.PendingPattern);

        foreach (var pending in held)
            File.SetLastWriteTimeUtc(pending, DateTime.UtcNow - TimeSpan.FromMinutes(10));

        Assert.Equal("deny", first!["permissionDecision"]!.GetValue<string>());
        Assert.NotEmpty(held);
        Assert.Null(await HookAsync(Write()));
    }

    private async Task EndBatchAsync(string session = "s1")
    {
        var payload = new JsonObject
        {
            ["hook_event_name"] = "PostToolBatch",
            ["session_id"] = session,
            ["cwd"] = Repository,
            ["tool_calls"] = new JsonArray(),
        };

        Assert.Equal(0, await FolderRules.SettleAsync(new StringReader(payload.ToJsonString()), Home, TestContext.Current.CancellationToken));
    }

    private static readonly string Background = string.Concat(Enumerable.Repeat("The suite grew out of a prototype, which is history worth reading once.\n", 300));

    private static readonly string LongRules =
        "# Unit tests\n\n" + Background
        + "## Hard rules\n\n- Classic asserts only.\n- One layout for every class.\n\n### Naming\n\nState the behaviour.\n\n"
        + "## History\n\n" + Background
        + "1. `[SetUp]` method first\n   and nothing above it\n- Tests MUST assert values,\n  not survival.\n\n" + Background;

    [Fact]
    public async Task PostToolUse_ForALongRuleFile_InjectsADigestHoldingEveryRuleAndNoBackground()
    {
        await File.WriteAllTextAsync(FooRules, LongRules, TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(ReadAnswered()));

        Assert.All(
            ["# Unit tests", "- Classic asserts only.", "- One layout for every class.", "State the behaviour.", "## History", "1. `[SetUp]` method first", "   and nothing above it", "- Tests MUST assert values,", "  not survival."],
            kept => Assert.Contains(kept, context, StringComparison.Ordinal));
        Assert.DoesNotContain("prototype", context, StringComparison.Ordinal);
        Assert.Contains("read_text path=\"" + FooRules + "\" verbose=true", context, StringComparison.Ordinal);
        Assert.InRange(context.Length, 1, 1_500);
    }

    [Theory]
    [InlineData("Never delete a test to make a suite go\ngreen unless the reviewer agrees.", "green unless the reviewer agrees.")]
    [InlineData("Every test must assert a value.", "Every test must assert a value.")]
    [InlineData("- Avoid sleeping in tests.", "- Avoid sleeping in tests.")]
    [InlineData("| Never use | Use |\n|---|---|\n| Substring | AsSpan |", "| Substring | AsSpan |")]
    [InlineData("# Coding rules\n\nOne type per file.", "One type per file.")]
    [InlineData("NEVER use:\n\n- Thread.Sleep\n- Task.Delay", "- Task.Delay")]
    [InlineData("**NEVER use:**\n\n- Thread.Sleep\n- Task.Delay", "- Task.Delay")]
    [InlineData("- Tests must:\n  - name the behaviour\n  - assert values", "  - assert values")]
    public async Task PostToolUse_ForALongRuleFile_KeepsEveryShapeARuleIsWrittenIn(string rule, string kept)
    {
        await File.WriteAllTextAsync(FooRules, Background + "\n" + rule + "\n\n## Notes\n\n" + Background, TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(ReadAnswered()));

        Assert.Contains(kept, context, StringComparison.Ordinal);
        Assert.DoesNotContain("prototype", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteAfterTheDigestOfALongRuleFile_IsNeitherDeniedNorConverted()
    {
        await File.WriteAllTextAsync(FooRules, LongRules, TestContext.Current.CancellationToken);

        await HookAsync(Read());
        await EndBatchAsync();

        Assert.Null(await HookAsync(Write()));
        Assert.Null(await HookAsync(Previewable()));
    }

    [Fact]
    public async Task PreToolUse_ForAPreviewableWriteBelowALongUnseenRuleFile_IsPreviewedWithTheDigestInsteadOfRefused()
    {
        await File.WriteAllTextAsync(FooRules, LongRules, TestContext.Current.CancellationToken);

        var converted = await HookAsync(Previewable());

        Assert.Null(converted!["permissionDecision"]);
        Assert.True(converted["updatedInput"]!["dryRun"]!.GetValue<bool>());
        Assert.Contains("- Classic asserts only.", Context(converted), StringComparison.Ordinal);
    }

    private const string ToolResultText = "1: class BarTests;";

    private static JsonObject ReadAnswered()
    {
        var payload = Read();
        payload["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ToolResultText });

        return payload;
    }

    private static string LayoutRules(int length)
    {
        var rules = new StringBuilder("# UnitTests\n\n## Test Class Layout\n\nOrder inside test class:\n\n1. `[SetUp]` method\n2. `Create()` factory helper for SUT\n", length + 64);

        while (rules.Length < length)
            rules.Append("- Never reorder the layout of the suite without asking.\n");

        return rules.ToString();
    }

    private static string[] ResultTexts(JsonObject? output) =>
        [.. output!["updatedToolOutput"]!.AsArray().Select(block => block!["text"]!.GetValue<string>())];

    [Fact]
    public async Task PostToolUse_ForRulesOverTheContextCap_AppendsThemWholeToTheToolResult()
    {
        var rules = LayoutRules(34_555);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var output = await HookAsync(ReadAnswered());
        var texts = ResultTexts(output);

        Assert.Null(output!["additionalContext"]);
        Assert.Equal(ToolResultText, texts[0]);
        Assert.Contains(rules.TrimEnd(), texts[1], StringComparison.Ordinal);
        Assert.Contains("UNIT RULES", texts[1], StringComparison.Ordinal);
        Assert.InRange(texts.Sum(text => text.Length), 1, FolderRules.ToolResultLimit);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteBelowRulesOverTheContextCap_DeniesWithTheWholeRules()
    {
        var rules = LayoutRules(34_555);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var denial = await HookAsync(Write());

        Assert.Equal("deny", denial!["permissionDecision"]!.GetValue<string>());
        Assert.Contains(rules.TrimEnd(), denial["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("it will not be stopped twice", denial["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteBelowRulesAReadOnlyDigested_DeniesItWithTheWholeRulesOnce()
    {
        var rules = LayoutRules(FolderRules.ContextLimit * 2);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var digest = Context(await HookAsync(Read()));
        await EndBatchAsync();
        var denial = await HookAsync(Write());
        await EndBatchAsync();
        var retry = await HookAsync(Write());

        Assert.DoesNotContain("1. `[SetUp]` method", digest, StringComparison.Ordinal);
        Assert.Contains(rules.TrimEnd(), denial!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(retry);
    }

    [Fact]
    public async Task PostToolUse_ForRulesThatOverflowOneToolResult_DefersTheRestAndTheWriteGateCarriesThem()
    {
        var outer = LayoutRules(30_000).Replace("# UnitTests", "# Outer", StringComparison.Ordinal);
        var inner = LayoutRules(30_000);
        await File.WriteAllTextAsync(Path.Combine(Repository, "UnitTests", "CLAUDE.md"), outer, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(FooRules, inner, TestContext.Current.CancellationToken);

        var appended = ResultTexts(await HookAsync(ReadAnswered()))[1];
        await EndBatchAsync();
        var denial = (await HookAsync(Write()))!["permissionDecisionReason"]!.GetValue<string>();

        Assert.Contains(outer.TrimEnd(), appended, StringComparison.Ordinal);
        Assert.DoesNotContain("--- " + FooRules + " ---", appended, StringComparison.Ordinal);
        Assert.Contains("1 more folder rule file(s) did not fit here and arrive whole with your next terse read or write below them: " + FooRules, appended, StringComparison.Ordinal);
        Assert.Contains(inner.TrimEnd(), denial, StringComparison.Ordinal);
        Assert.DoesNotContain("# Outer", denial, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForARuleLargerThanAToolResult_AppendsItsOpeningVerbatimAndWhereTheRestStarts()
    {
        var rules = LayoutRules(FolderRules.ToolResultLimit * 2);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var texts = ResultTexts(await HookAsync(ReadAnswered()));

        Assert.Contains(rules[..1_000], texts[1], StringComparison.Ordinal);
        Assert.Matches("read_text path=\"" + Regex.Escape(FooRules) + "\" startLine=[0-9]+", texts[1]);
        Assert.InRange(texts.Sum(text => text.Length), 1, FolderRules.ToolResultLimit);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteBelowARuleLargerThanAToolResult_KeepsDenyingUntilTheRuleFileIsRead()
    {
        var rules = LayoutRules(FolderRules.ToolResultLimit * 2);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var first = (await HookAsync(Write()))!["permissionDecisionReason"]!.GetValue<string>();
        await EndBatchAsync();
        var unread = await HookAsync(Write());
        await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = FooRules, ["startLine"] = 2 }));
        await EndBatchAsync();
        var read = await HookAsync(Write());

        Assert.Contains("MUST read", first, StringComparison.Ordinal);
        Assert.Contains("it is stopped again until every rule below has arrived whole or been read", first, StringComparison.Ordinal);
        Assert.DoesNotContain("will not be stopped twice", first, StringComparison.Ordinal);
        Assert.Equal("deny", unread!["permissionDecision"]!.GetValue<string>());
        Assert.Null(read);
    }

    [Fact]
    public async Task PostToolUse_ForAReadTextOfTheRuleFileThatReturnsOnlyItsSectionMap_KeepsTheWriteDenied()
    {
        await File.WriteAllTextAsync(FooRules, LayoutRules(FolderRules.ContextLimit * 2), TestContext.Current.CancellationToken);

        await HookAsync(Read());
        await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = FooRules, ["headings"] = true }));
        await HookAsync(Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = FooRules }));
        await EndBatchAsync();
        var write = await HookAsync(Write());

        Assert.Equal("deny", write!["permissionDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task PreToolUse_ForASiblingWriteBelowARuleSeenOnlyAsADigest_DeniesItWithTheRulesUntilTheBatchEnds()
    {
        await File.WriteAllTextAsync(FooRules, LayoutRules(FolderRules.ContextLimit * 2), TestContext.Current.CancellationToken);

        await HookAsync(Read());
        await EndBatchAsync();
        var first = await HookAsync(Write());
        var sibling = await HookAsync(Write());

        Assert.Equal("deny", first!["permissionDecision"]!.GetValue<string>());
        Assert.Equal("deny", sibling!["permissionDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task PostToolUse_ForRulesBesideAToolResultTooLargeToShareItsRoom_DigestsThemIntoContextAndKeepsTheWriteDenied()
    {
        var rules = LayoutRules(34_555);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);
        var payload = Read();
        payload["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = new string('r', 40_000) });

        var output = await HookAsync(payload);
        await EndBatchAsync();
        var write = await HookAsync(Write());

        Assert.Null(output!["updatedToolOutput"]);
        Assert.Contains("MUST read", Context(output), StringComparison.Ordinal);
        Assert.InRange(Context(output).Length, 1, FolderRules.ContextLimit);
        Assert.Contains(rules.TrimEnd(), write!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_WhenAWholeDenialCannotBeWritten_KeepsTheDigestedRulePartialSoTheNextWriteIsStillDenied()
    {
        await File.WriteAllTextAsync(FooRules, LayoutRules(FolderRules.ContextLimit * 2), TestContext.Current.CancellationToken);
        await HookAsync(Read());
        await EndBatchAsync();
        var write = Write();
        write["session_id"] = "s1";
        write["cwd"] = Repository;
        using var broken = new BrokenWriter();

        await FolderRules.RunAsync(new StringReader(write.ToJsonString()), broken, Home, TestContext.Current.CancellationToken);
        await EndBatchAsync();
        var retry = await HookAsync(Write());

        Assert.Equal("deny", retry!["permissionDecision"]!.GetValue<string>());
    }

    [Fact]
    public async Task PreToolUse_ForAWriteBelowRulesThatOverflowOneDenial_SaysItStopsTheRetryUntilTheRestArrives()
    {
        await File.WriteAllTextAsync(Path.Combine(Repository, "UnitTests", "CLAUDE.md"), LayoutRules(30_000), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(FooRules, LayoutRules(30_000).Replace("# UnitTests", "# Foo", StringComparison.Ordinal), TestContext.Current.CancellationToken);

        var reason = (await HookAsync(Write()))!["permissionDecisionReason"]!.GetValue<string>();

        Assert.Contains("it is stopped again until every rule below has arrived whole or been read", reason, StringComparison.Ordinal);
        Assert.Contains("1 more folder rule file(s) did not fit here", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("will not be stopped twice", reason, StringComparison.Ordinal);
    }

    private async Task<string> TwinWorktreeAsync()
    {
        var worktree = Path.Combine(sandbox.FullName, "repo-wt");
        Directory.CreateDirectory(Path.Combine(worktree, ".git"));
        Directory.CreateDirectory(Path.Combine(worktree, "UnitTests", "Foo"));
        await File.WriteAllTextAsync(Path.Combine(worktree, "UnitTests", "CLAUDE.md"), "UNIT RULES", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(worktree, "UnitTests", "Foo", "CLAUDE.md"), "FOO RULES", TestContext.Current.CancellationToken);

        return worktree;
    }

    private static JsonObject TwinRead() => Call("PostToolUse", "mcp__terse-sharp__read_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs", ["workspace"] = "repo-wt" });

    private static JsonObject TwinWrite() =>
        Call("PreToolUse", "mcp__terse-sharp__resx_set", new() { ["path"] = "UnitTests/Foo/NewTests.cs", ["key"] = "Title", ["value"] = "Title", ["workspace"] = "repo-wt" });

    private static JsonObject Listing()
    {
        var call = Call("PostToolUse", "mcp__terse-sharp__search_symbols", new() { ["query"] = "BarTests" });
        call["tool_response"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "1 symbols\nUnitTests\\Foo\\BarTests.cs:1-1  class BarTests" });

        return call;
    }

    [Fact]
    public async Task PostToolUse_ForTwoRuleFilesWithTheSameText_InjectsTheTextOnceAndPointsTheSecondAtTheFirst()
    {
        var unit = Path.Combine(Repository, "UnitTests", "CLAUDE.md");
        await File.WriteAllTextAsync(unit, "SHARED RULES", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(FooRules, "SHARED RULES", TestContext.Current.CancellationToken);

        var context = Context(await HookAsync(Read()));

        Assert.Equal(context.IndexOf("SHARED RULES", StringComparison.Ordinal), context.LastIndexOf("SHARED RULES", StringComparison.Ordinal));
        Assert.Contains("--- " + FooRules + " --- the same text as " + unit + " above", context, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAWorktreeTwinOfRulesTheSessionWasShown_PointsAtThemInsteadOfResendingTheirText()
    {
        var worktree = await TwinWorktreeAsync();
        var first = Context(await HookAsync(Read()));
        var twin = Context(await HookAsync(TwinRead()));

        Assert.Contains("FOO RULES", first, StringComparison.Ordinal);
        Assert.DoesNotContain("FOO RULES", twin, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", twin, StringComparison.Ordinal);
        Assert.Contains("--- " + Path.Combine(worktree, "UnitTests", "Foo", "CLAUDE.md") + " --- the same text as a rules file this session was already shown whole", twin, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteBelowAWorktreeTwinOfRulesShownWhole_DeniesWithAPointerNotTheText()
    {
        await TwinWorktreeAsync();
        await HookAsync(Read());
        await EndBatchAsync();
        var denial = await HookAsync(TwinWrite());
        await EndBatchAsync();
        var retry = await HookAsync(TwinWrite());

        var reason = denial!["permissionDecisionReason"]!.GetValue<string>();
        Assert.Equal("deny", denial["permissionDecision"]!.GetValue<string>());
        Assert.DoesNotContain("FOO RULES", reason, StringComparison.Ordinal);
        Assert.Contains("the same text as a rules file this session was already shown whole", reason, StringComparison.Ordinal);
        Assert.Null(retry);
    }

    [Fact]
    public async Task SessionStart_AfterACompaction_ForgetsTheTextSoAWorktreeTwinCarriesItAgain()
    {
        await TwinWorktreeAsync();
        await HookAsync(Read());
        await HookAsync(new JsonObject { ["hook_event_name"] = "SessionStart", ["source"] = "compact" });

        Assert.Contains("FOO RULES", Context(await HookAsync(TwinRead())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostToolUse_ForAListingThatNamesAFileBelowUnseenRules_InjectsOnePointerPerFolderAndNoText()
    {
        var first = Context(await HookAsync(Listing()));
        var second = await HookAsync(Listing());

        Assert.Contains("rules: " + FooRules + " - read it before editing below its folder", first, StringComparison.Ordinal);
        Assert.DoesNotContain("FOO RULES", first, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIT RULES", first, StringComparison.Ordinal);
        Assert.Null(second);
    }

    [Fact]
    public async Task PostToolUse_ForAReadAfterAListingPointedAtTheRules_InjectsTheirTextWhole()
    {
        await HookAsync(Listing());
        await EndBatchAsync();

        var read = Context(await HookAsync(Read()));

        Assert.Contains("UNIT RULES", read, StringComparison.Ordinal);
        Assert.Contains("FOO RULES", read, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAWriteAfterAListingPointedAtTheRules_IsDeniedWithTheirText()
    {
        await HookAsync(Listing());
        await EndBatchAsync();

        var denial = await HookAsync(Write());

        Assert.Equal("deny", denial?["permissionDecision"]?.GetValue<string>());
        Assert.Contains("FOO RULES", denial!["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Listings_AreAdvertisedToolsThatNeverWriteAndExcludeTheReads()
    {
        var advertised = typeof(FolderRules).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        Assert.All(FolderRules.Listings, tool => Assert.Contains(tool, advertised));
        Assert.All(FolderRules.Listings, tool => Assert.DoesNotContain(tool, FolderRules.Writers));
        Assert.All(["read_text", "get_file_outline", "get_symbol_source", "get_type_outline", "analyze"], tool => Assert.DoesNotContain(tool, FolderRules.Listings));
    }

    private static JsonObject Previewable() =>
        Call("PreToolUse", "mcp__terse-sharp__write_text", new() { ["path"] = "UnitTests/Foo/NewTests.cs", ["content"] = "class NewTests;", ["force"] = true });

    [Fact]
    public async Task PreToolUse_ForAPreviewableWriteBelowUnseenRules_RunsItAsADryRunCarryingTheRules()
    {
        var converted = await HookAsync(Previewable());

        Assert.Null(converted!["permissionDecision"]);
        Assert.True(converted["updatedInput"]!["dryRun"]!.GetValue<bool>());
        Assert.Equal("class NewTests;", converted["updatedInput"]!["content"]!.GetValue<string>());
        Assert.Equal("UnitTests/Foo/NewTests.cs", converted["updatedInput"]!["path"]!.GetValue<string>());
        Assert.Contains("FOO RULES", Context(converted), StringComparison.Ordinal);
        Assert.Contains("wrote NOTHING", Context(converted), StringComparison.Ordinal);
        Assert.Contains("it is not converted twice", Context(converted), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAPreviewableWriteAfterItsConvertedBatchEnds_AllowsTheRealWrite()
    {
        await HookAsync(Previewable());
        await EndBatchAsync();

        Assert.Null(await HookAsync(Previewable()));
        Assert.Null(await HookAsync(Call("PostToolUse", "mcp__terse-sharp__write_text", new() { ["path"] = "UnitTests/Foo/NewTests.cs" })));
    }

    [Fact]
    public async Task PreToolUse_ForParallelPreviewableWritesBelowUnseenRules_ConvertsEachWithTheRules()
    {
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => HookAsync(Previewable())));
        await EndBatchAsync();

        Assert.All(answers, answer => Assert.True(answer!["updatedInput"]!["dryRun"]!.GetValue<bool>()));
        Assert.All(answers, answer => Assert.Contains("FOO RULES", Context(answer), StringComparison.Ordinal));
        Assert.Null(await HookAsync(Previewable()));
    }

    [Fact]
    public async Task PreToolUse_ForAPreviewableWriteBelowRulesOverTheContextCap_DeniesWithTheWholeRulesInstead()
    {
        var rules = LayoutRules(34_555);
        await File.WriteAllTextAsync(FooRules, rules, TestContext.Current.CancellationToken);

        var answer = await HookAsync(Previewable());

        Assert.Equal("deny", answer!["permissionDecision"]!.GetValue<string>());
        Assert.Null(answer["updatedInput"]);
        Assert.Contains(rules.TrimEnd(), answer["permissionDecisionReason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreToolUse_ForAnEditTextBelowUnseenRules_ConvertsItAndAToPathMoveIsStillDenied()
    {
        var edit = Call("PreToolUse", "mcp__terse-sharp__edit_text", new() { ["path"] = "UnitTests/Foo/BarTests.cs", ["oldText"] = "class BarTests;", ["newText"] = "class BarTests { }" });
        var move = Call("PreToolUse", "mcp__terse-sharp__edit_text", new() { ["path"] = "UnitTests/Foo/Notes.md", ["section"] = "## A", ["toPath"] = "UnitTests/Foo/Other.md" });
        move["session_id"] = "s2";

        var converted = await HookAsync(edit);

        Assert.True(converted!["updatedInput"]!["dryRun"]!.GetValue<bool>());
        Assert.Equal("class BarTests;", converted["updatedInput"]!["oldText"]!.GetValue<string>());
        Assert.Equal("deny", (await HookAsync(move))!["permissionDecision"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("stage")]
    public async Task PreToolUse_ForAWriteTextModeThatMintsNoToken_StillDeniesWithTheRules(string mode)
    {
        var answer = await HookAsync(Call("PreToolUse", "mcp__terse-sharp__write_text", new() { ["path"] = "UnitTests/Foo/NewTests.cs", ["content"] = "class NewTests;", [mode] = true }));

        Assert.Equal("deny", answer!["permissionDecision"]!.GetValue<string>());
        Assert.Null(answer["updatedInput"]);
    }
}
