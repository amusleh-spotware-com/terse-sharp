namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class RemainingToolsE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task GetTypeOutline_ListsTheMembersWithoutBodies()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.OrderService" });

        Assert.Contains("  OrderService.Submit  ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("repository.Submit(order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithAMemberId_ReturnsAnActionableError()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "M:Fixture.Trading.OrderService.Unused" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred invoking", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithAnUnparseablePattern_ReturnsAnActionableError()
    {
        var text = await server.CallAsync("search_regex", new() { ["pattern"] = "([a-z" });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred invoking", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithDryRun_ShowsTheNewDeclaration()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["declaration"] = "public int Unused() => 11;",
            ["dryRun"] = true,
        });

        Assert.Contains("+", text, StringComparison.Ordinal);
        Assert.Contains("11", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_ReportsTheExitCodeAndNoMsBuildSpew()
    {
        var text = await server.CallAsync("build", new() { ["verbose"] = true });

        Assert.Contains("exitCode=0", text, StringComparison.Ordinal);
        Assert.Contains("0 diagnostics", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Determining projects to restore", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_WithAProjectOutsideTheWorkspace_IsRefused()
    {
        var outside = Path.Combine(TerseServerFixture.RepositoryRoot, "src", "TerseSharp.Core", "TerseSharp.Core.csproj");

        var text = await server.CallAsync("build", new() { ["project"] = outside });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_OnAProjectlessFixture_ReportsTheOutcomeNotSilence()
    {
        var text = await server.CallAsync("run_tests", []);

        Assert.Contains("exitCode=", text, StringComparison.Ordinal);
        Assert.Contains("total=0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnABinaryFile_IsRefused()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/bin/Debug/net11.0/Fixture.Trading.dll",
        });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("This program cannot be run in DOS mode", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WhenMoreMatchThanTheCap_ReportsTheRealTotal()
    {
        var capped = await server.CallAsync("find_files", new() { ["glob"] = "*.cs", ["maxResults"] = 2 });
        var all = await server.CallAsync("find_files", new() { ["glob"] = "*.cs", ["maxResults"] = 500 });

        var total = Total(capped);

        Assert.Equal(Total(all), total);
        Assert.Contains(" truncated", capped, StringComparison.Ordinal);
        Assert.True(total > 3, capped);
    }

    [Fact]
    public async Task UnloadWorkspace_ThenReload_Works()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");

        Assert.Contains("unloaded", await server.CallAsync("unload_workspace", new() { ["path"] = solution }), StringComparison.Ordinal);

        var reloaded = await server.CallAsync("load_workspace", new() { ["path"] = solution });

        Assert.Contains("projects=1", reloaded, StringComparison.Ordinal);
    }

    private static int Total(string response)
    {
        var newline = response.IndexOf('\n');
        var summary = response.AsSpan(0, newline < 0 ? response.Length : newline);
        var slash = summary.IndexOf('/');
        var counted = slash < 0 ? summary : summary[(slash + 1)..];

        return int.Parse(counted[..counted.IndexOf(' ')], CultureInfo.InvariantCulture);
    }
    [Fact]
    public async Task Build_WhenClean_AnswersInOneLineUnlessVerboseIsAsked()
    {
        var quiet = await server.CallAsync("build", new() { ["force"] = true });

        var verdict = quiet.Split('\n')[0];

        Assert.StartsWith("build ok", verdict, StringComparison.Ordinal);
        Assert.Contains("errors=0 warnings=0", verdict, StringComparison.Ordinal);
        Assert.True(verdict.Length < 120, quiet);
        Assert.All(quiet.Split('\n').Skip(1), line => Assert.True(IsFraming(line), line));
    }

    [Fact]
    public async Task FindFiles_WithPatternInsteadOfGlob_AnswersTheSameAsGlob()
    {
        var byGlob = await server.CallAsync("find_files", new() { ["glob"] = "*.csproj" });
        var byPattern = await server.CallAsync("find_files", new() { ["pattern"] = "*.csproj" });

        Assert.Equal(byGlob, byPattern);
        Assert.Contains("Fixture.Trading.csproj", byPattern, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithNeitherGlobNorPattern_AnswersAStructuredError()
    {
        var text = await server.CallAsync("find_files", []);

        Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred invoking", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnloadWorkspace_WithWorkspaceInsteadOfPath_UnloadsAndThenReloads()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");

        var unloaded = await server.CallAsync("unload_workspace", new() { ["workspace"] = solution });

        Assert.Contains("unloaded", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred invoking", unloaded, StringComparison.Ordinal);
        Assert.Contains("projects=1", await server.CallAsync("load_workspace", new() { ["path"] = solution }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_WithAFilter_KeepsOnlyMatchingProjects()
    {
        var matching = await server.CallAsync("list_projects", new() { ["filter"] = "Trading" });
        var missing = await server.CallAsync("list_projects", new() { ["filter"] = "Hosting" });

        Assert.Contains("Fixture.Trading", matching, StringComparison.Ordinal);
        Assert.StartsWith("1 projects", matching, StringComparison.Ordinal);
        Assert.Equal("0 projects", missing);
        Assert.DoesNotContain("Fixture.Trading", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListWorkspaces_PrintsThePathUnloadWorkspaceTakes()
    {
        var listed = await server.CallAsync("list_workspaces", []);
        var path = listed
            .Split('\n')
            .Select(line => line.Split("  ")[0])
            .First(candidate => candidate.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase));

        Assert.True(Path.IsPathRooted(path), listed);

        var unloaded = await server.CallAsync("unload_workspace", new() { ["path"] = path });

        Assert.Contains("unloaded", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("not loaded", unloaded, StringComparison.Ordinal);

        await server.CallAsync("load_workspace", new() { ["path"] = path });
    }

    [Fact]
    public async Task UnloadWorkspace_AcceptsTheShortPathLoadWorkspaceAndStatusPrint()
    {
        var loaded = await server.CallAsync("load_workspace", new()
        {
            ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
        });

        Assert.Contains("FixtureSolution.slnx", loaded, StringComparison.Ordinal);
        Assert.DoesNotContain(TerseServerFixture.FixtureRoot, loaded, StringComparison.Ordinal);

        var unloaded = await server.CallAsync("unload_workspace", new() { ["path"] = "FixtureSolution.slnx" });

        Assert.Contains("unloaded", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("not loaded", unloaded, StringComparison.Ordinal);

        await server.CallAsync("load_workspace", new()
        {
            ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
        });
    }

    [Fact]
    public async Task WorkspaceStatus_Verbose_BreaksTheAdvertisedTotalIntoTheFourThingsItIsSpentOn()
    {
        await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        var plain = await server.CallAsync("workspace_status", []);
        var text = await server.CallAsync("workspace_status", new() { ["verbose"] = true });
        var advertised = text.IndexOf("advertised=", StringComparison.Ordinal);

        Assert.DoesNotContain("toolDescriptions=", plain, StringComparison.Ordinal);
        Assert.True(advertised >= 0, text);

        var total = Counted(text, " tools ", advertised);
        var toolDescriptions = Counted(text, "toolDescriptions=", 0);
        var parameterDescriptions = Counted(text, "parameterDescriptions=", 0);
        var schemaFrame = Counted(text, "schemaFrame=", 0);
        var names = Counted(text, "names=", 0);
        var sum = toolDescriptions + parameterDescriptions + schemaFrame + names;

        Assert.All<int>([toolDescriptions, parameterDescriptions, schemaFrame, names], part => Assert.True(part > 0, text));
        Assert.InRange(sum, total, total + 3);
        Assert.True(toolDescriptions + parameterDescriptions > total / 2, text);
    }

    private static int Counted(string text, string key, int from)
    {
        var start = text.IndexOf(key, from, StringComparison.Ordinal) + key.Length;
        var end = start;

        while (end < text.Length && char.IsAsciiDigit(text[end]))
            end++;

        return int.Parse(text.AsSpan(start, end - start), CultureInfo.InvariantCulture);
    }

    private static bool IsFraming(string line) => ToolCensus.IsFraming(line);

    [Fact]
    public async Task WorkspaceStatus_Verbose_RanksTheToolsWhoseParameterDescriptionsCostMost()
    {
        await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        var text = await server.CallAsync("workspace_status", new() { ["verbose"] = true });
        const string Marker = "parameterDescriptions, costliest first: ";
        var at = text.IndexOf(Marker, StringComparison.Ordinal);

        Assert.True(at >= 0, text);

        var entries = text[(at + Marker.Length)..].Split('\n')[0].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.InRange(entries.Length, 1, 10);

        var costs = new List<int>(entries.Length);

        foreach (var entry in entries)
        {
            var parts = entry.Split('=');

            Assert.Equal(2, parts.Length);
            Assert.NotEmpty(parts[0]);
            costs.Add(int.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        Assert.True(costs[0] > 0, text);

        for (var index = 1; index < costs.Count; index++)
            Assert.True(costs[index - 1] >= costs[index], text);
    }

    [Fact]
    public async Task UnloadWorkspace_ByTheSolutionStemOtherToolsResolve_UnloadsIt()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");

        var unloaded = await server.CallAsync("unload_workspace", new() { ["path"] = "FixtureSolution" });
        var listed = await server.CallAsync("list_workspaces", []);

        await server.CallAsync("load_workspace", new() { ["path"] = solution });

        Assert.Contains("unloaded", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("not loaded", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", unloaded, StringComparison.Ordinal);
        Assert.DoesNotContain("FixtureSolution.slnx", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnloadWorkspace_ForAPathFragmentNoNameMatches_UnloadsNothingAndListsTheLoadedSolutions()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");

        var unloaded = await server.CallAsync("unload_workspace", new() { ["path"] = "Fixture" });
        var listed = await server.CallAsync("list_workspaces", []);

        await server.CallAsync("load_workspace", new() { ["path"] = solution });

        Assert.Contains("not loaded - loaded: ", unloaded, StringComparison.Ordinal);
        Assert.Contains("FixtureSolution.slnx", unloaded, StringComparison.Ordinal);
        Assert.Contains("FixtureSolution.slnx", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_OnACsFileAProjectCompiles_IsCompileGatedWithoutForce()
    {
        var order = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution", "src", "Fixture.Trading", "Order.cs");
        var original = await File.ReadAllTextAsync(order, TestContext.Current.CancellationToken);
        var broken = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/Order.cs",
            ["content"] = original + "\nfile sealed class GateProbe\n{\n    public int Broken => MissingHelperNobodyDeclares();\n}\n",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("is a C# file", broken, StringComparison.Ordinal);
        Assert.Contains("would be rolled back", broken, StringComparison.Ordinal);
        Assert.Contains("MissingHelperNobodyDeclares", broken, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllTextAsync(order, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Analyze_WithExclude_DropsTheFilesTheGlobNamesAndRefusesWhenItDropsEveryOne()
    {
        var whole = await server.CallAsync("analyze", new() { ["path"] = "src/Fixture.Trading" });
        var position = whole.Split('\n').SelectMany(line => line.Split(' ')).FirstOrDefault(word => word.Contains(".cs:", StringComparison.Ordinal));

        Assert.NotNull(position);

        var name = Path.GetFileName(position[..(position.IndexOf(".cs:", StringComparison.Ordinal) + ".cs".Length)]);
        var narrowed = await server.CallAsync("analyze", new() { ["path"] = "src/Fixture.Trading", ["exclude"] = "**/" + name });
        var none = await server.CallAsync("analyze", new() { ["path"] = "src/Fixture.Trading", ["exclude"] = "**" });

        Assert.Contains(name, whole, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", narrowed, StringComparison.Ordinal);
        Assert.DoesNotContain(name + ":", narrowed, StringComparison.Ordinal);
        Assert.StartsWith("ERROR InvalidArgument", none, StringComparison.Ordinal);
        Assert.Contains("exclude=** dropped every document", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_WithProjects_BuildsEachUnderItsOwnProjectLine()
    {
        var text = await server.CallAsync("build", new() { ["projects"] = new[] { "Fixture.Trading", "NoSuchProject" }, ["force"] = true });
        var trading = text.IndexOf("Fixture.Trading\n", StringComparison.Ordinal);
        var missing = text.IndexOf("NoSuchProject\n", StringComparison.Ordinal);

        Assert.StartsWith("1/2 projects", text, StringComparison.Ordinal);
        Assert.True(trading >= 0 && missing > trading, text);
        Assert.StartsWith("build ok", text[(trading + "Fixture.Trading\n".Length)..], StringComparison.Ordinal);
        Assert.StartsWith("ERROR", text[(missing + "NoSuchProject\n".Length)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_WithProjectAndProjects_IsRefusedRatherThanDroppingOne()
    {
        var text = await server.CallAsync("build", new() { ["project"] = "Fixture.Trading", ["projects"] = new[] { "Fixture.Trading" } });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("projects= was passed together with project=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithExcludeAlone_SaysTheSolutionPassWasScopedToDocuments()
    {
        var text = await server.CallAsync("analyze", new() { ["exclude"] = "**/no-such-dir/**", ["includeDeadCode"] = false, ["minSeverity"] = "error" });
        var scoped = await server.CallAsync("analyze", new() { ["path"] = "src/Fixture.Trading", ["exclude"] = "**/no-such-dir/**", ["includeDeadCode"] = false, ["minSeverity"] = "error" });

        Assert.Contains("NOTE exclude= scopes this pass to the documents it keeps", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTE exclude= scopes this pass", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_ANewCsFileRefusedForWantOfForce_IsReplayedByTheTokenPlusForceAlone()
    {
        var refused = await server.CallAsync("write_text", new()
        {
            ["path"] = "TokenForcedProbe.cs",
            ["content"] = "namespace Fixture;\n\npublic sealed class TokenForcedProbe;\n",
        });
        var token = refused[(refused.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..].Trim();

        var replayed = await server.CallAsync("write_text", new() { ["retryWith"] = token, ["force"] = true, ["dryRun"] = true });

        Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", replayed, StringComparison.Ordinal);
        Assert.Contains("TokenForcedProbe.cs", replayed, StringComparison.Ordinal);
        Assert.Contains("+public sealed class TokenForcedProbe;", replayed, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(TerseServerFixture.FixtureRoot, "TokenForcedProbe.cs")));
    }

    [Fact]
    public async Task WriteText_ANewFileWhoseContentUsesTheOtherLineEnding_SaysWhichEndingItWrote()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution");
        var solution = await File.ReadAllTextAsync(Path.Combine(root, "FixtureSolution.slnx"), TestContext.Current.CancellationToken);
        var windows = solution.AsSpan().Count("\r\n");
        var workspaceCrlf = solution.AsSpan().Count('\n') - windows <= windows;
        var (written, given, other, own) = workspaceCrlf ? ("crlf", "lf", "\n", "\r\n") : ("lf", "crlf", "\r\n", "\n");

        var converted = await server.CallAsync("write_text", new() { ["path"] = "I983Probe.md", ["content"] = "one" + other + "two" + other, ["dryRun"] = true });
        var kept = await server.CallAsync("write_text", new() { ["path"] = "I983Probe.md", ["content"] = "one" + own + "two" + own, ["dryRun"] = true });

        Assert.Contains("NOTE lineEndings=" + written + " (content was " + given + ")", converted, StringComparison.Ordinal);
        Assert.DoesNotContain("lineEndings=", kept, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, "I983Probe.md")));
    }

    [Fact]
    public async Task WriteText_ANewCsFileAProjectGlobs_IsCompileGatedWithoutForce()
    {
        const string Probe = "src/Fixture.Trading/NeverForcedProbe.cs";
        var landing = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class NeverForcedProbe;\n", ["dryRun"] = true });
        var broken = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class NeverForcedProbe\n{\n    public int Broken => MissingHelperNobodyDeclares();\n}\n", ["dryRun"] = true });

        Assert.DoesNotContain("ERROR", landing, StringComparison.Ordinal);
        Assert.DoesNotContain("is a C# file", landing, StringComparison.Ordinal);
        Assert.Contains("NeverForcedProbe", landing, StringComparison.Ordinal);
        Assert.DoesNotContain("is a C# file", broken, StringComparison.Ordinal);
        Assert.Contains("would be rolled back", broken, StringComparison.Ordinal);
        Assert.Contains("MissingHelperNobodyDeclares", broken, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution", "src", "Fixture.Trading", "NeverForcedProbe.cs")));
    }

    [Fact]
    public async Task WriteText_ANewCsFileNoProjectCompiles_IsStillRefusedWithoutForce()
    {
        var text = await server.CallAsync("write_text", new() { ["path"] = "NeverForcedProbe.cs", ["content"] = "namespace Fixture;\n\npublic sealed class NeverForcedProbe;\n", ["dryRun"] = true });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'NeverForcedProbe.cs' is a C# file", text, StringComparison.Ordinal);
        Assert.Contains("no loaded project compiles this path", text, StringComparison.Ordinal);
        Assert.Contains("create it with write_text force=true", text, StringComparison.Ordinal);
        Assert.Contains("\nretryWith=r", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_ABatchOfNewCsFilesAProjectGlobs_LandsWithoutForce()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["files"] = new object[]
            {
                new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/BatchProbeOne.cs", ["content"] = "namespace Fixture.Trading;\n\npublic sealed class BatchProbeOne;\n" },
                new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/BatchProbeTwo.cs", ["content"] = "namespace Fixture.Trading;\n\npublic sealed class BatchProbeTwo;\n" },
            },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("only with force", text, StringComparison.Ordinal);
        Assert.Contains("BatchProbeOne.cs", text, StringComparison.Ordinal);
        Assert.Contains("BatchProbeTwo.cs", text, StringComparison.Ordinal);
    }
}
