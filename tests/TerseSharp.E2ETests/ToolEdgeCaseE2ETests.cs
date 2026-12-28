using System.Diagnostics;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class ToolEdgeCaseE2ETests(TerseServerFixture server)
{
    private static readonly TimeSpan IndexBudget = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task ReadText_WithStartAfterEnd_ReturnsNoLinesRatherThanFailing()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = 9,
            ["endLine"] = 3,
        });

        Assert.StartsWith("0 lines", text, StringComparison.Ordinal);
        Assert.Contains("(total=5)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithARangeBeyondTheFile_ReturnsNoLines()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = 9000,
            ["endLine"] = 9100,
        });

        Assert.StartsWith("0 lines", text, StringComparison.Ordinal);
        Assert.Contains("(total=5)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithNegativeLines_ClampsToTheStartOfTheFile()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = -50,
            ["endLine"] = 2,
        });

        Assert.Contains("1: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithMaxLinesOne_ReturnsOneLineAndSaysItTruncated()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["maxLines"] = 1 });

        Assert.StartsWith("1/", text, StringComparison.Ordinal);
        Assert.DoesNotContain("2: ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnADirectory_ReturnsAnError()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "src" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OutsideTheWorkspace_IsRefused()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "../../../../etc/passwd" });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithMaxResultsOne_TruncatesAndSaysSo()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "*.cs", ["maxResults"] = 1 });

        Assert.StartsWith("1/", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithADoubleStarGlob_MatchesAcrossDirectories()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs" });

        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithAnInvalidPattern_ReturnsAnErrorWithARemedy()
    {
        var text = await server.CallAsync("search_regex", new() { ["pattern"] = "(", ["glob"] = "*.cs" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithACatastrophicPattern_StillCompletes()
    {
        var text = await server.CallAsync("search_regex", new() { ["pattern"] = "(a+)+$", ["glob"] = "*.cs" });

        Assert.Contains("matches", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WhenTheExpressionOutlastsItsLimitInsideTheWorkspace_AnswersTimeoutNamingTheFile()
    {
        var text = await server.CallAsync("search_regex", new() { ["query"] = "^(.+)+~$", ["glob"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.StartsWith(
            "ERROR Timeout: the expression '^(.+)+~$' ran past its 2 s limit in src/Fixture.Trading/OrderService.cs, so the search stopped and no match is shown\nremedy: simplify the expression",
            text.Replace('\\', '/').ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WhenTheExpressionOutlastsItsLimitInOneFileUnderRoot_ShowsNoMatchFromTheOthersAsIfComplete()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i1069-");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "clean.txt"), "~\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "slow.txt"), new string('a', 200) + "\n", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("search_regex", new() { ["query"] = "^(.+)+~$|^~$", ["root"] = directory.FullName });

            Assert.StartsWith("ERROR Timeout: the expression '^(.+)+~$|^~$' ran past its 2 s limit in slow.txt, so the search stopped and no match is shown", text, StringComparison.Ordinal);
            Assert.Contains("remedy: simplify the expression", text, StringComparison.Ordinal);
            Assert.DoesNotContain("clean.txt", text, StringComparison.Ordinal);
            Assert.DoesNotContain("server defect", text, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task SearchRegex_WithLookaround_FallsBackAndStillAnswers()
    {
        var text = await server.CallAsync("search_regex", new() { ["pattern"] = "public(?=\\s)", ["glob"] = "*.cs" });

        Assert.Contains("matches", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_ForSomethingAbsent_ReportsZeroRatherThanFailing()
    {
        var text = await server.CallAsync("search_text", new() { ["pattern"] = "zzz-no-such-token-zzz" });

        Assert.Contains("0 matches", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_ForAnAbsentQueryShapedLikeAFileName_NamesTheFileTools()
    {
        var single = await server.CallAsync("search_text", new() { ["query"] = "NoSuchProbeRepository.cs" });
        var batched = await server.CallAsync("search_text", new() { ["queries"] = new[] { "OrderService", "src/NoSuchProbe/Folder.json" } });

        Assert.Contains("NOTE 'NoSuchProbeRepository.cs' looks like a file name - find_files name=\"NoSuchProbeRepository.cs\" finds the file, glob= searches inside it", single, StringComparison.Ordinal);
        Assert.Contains("NOTE q2 'src/NoSuchProbe/Folder.json' looks like a file name", batched, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTE q1", batched, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_ForAnAbsentQueryThatIsNoFileName_AddsNoFileHint()
    {
        var text = await server.CallAsync("search_text", new() { ["query"] = "zzz-no-such-token-zzz" });

        Assert.DoesNotContain("looks like a file name", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_WithAMalformedId_NamesTheErrorAndSuggestsSearch()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "notanid" });

        Assert.Contains("ERROR SymbolNotFound", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OnANonCsharpFile_ReportsDocumentNotFound()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "appsettings.json" });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithoutSignatures_IsCheaperAndKeepsEveryId()
    {
        var full = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderBook.cs" });
        var lean = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["signatures"] = false,
        });

        Assert.True(lean.Length < full.Length, $"lean={lean.Length} full={full.Length}");
        Assert.Contains("  OrderBook.TotalVolume  ", lean, StringComparison.Ordinal);
        Assert.DoesNotContain("decimal TotalVolume(string symbol)", lean, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithMaxResultsOne_TruncatesButStillCountsThemAll()
    {
        var text = await server.CallAsync("find_usages", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["maxResults"] = 1,
        });

        Assert.StartsWith("1/4 usages in ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_ReportsWorkspaceRelativePaths()
    {
        var text = await server.CallAsync("find_usages", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
        });

        Assert.Contains("src", text, StringComparison.Ordinal);
        Assert.DoesNotContain(TerseServerFixture.FixtureRoot, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithAnUnknownSeverity_FallsBackInsteadOfFailing()
    {
        var text = await server.CallAsync("analyze", new() { ["minSeverity"] = "nonsense" });

        Assert.Contains("diagnostics", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_ReportsWorkspaceRelativePaths()
    {
        var text = await server.CallAsync("analyze", new() { ["minSeverity"] = "info" });

        Assert.DoesNotContain(TerseServerFixture.FixtureRoot, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WhenTheSnippetIsAbsent_RefusesAndSaysHowManyItMatched()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "appsettings.json",
            ["oldText"] = "no-such-snippet-anywhere",
            ["newText"] = "x",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("oldText matched 0 times, expected exactly 1 (line endings and whitespace were already normalized before this verdict)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XamlOutline_OnACsharpFile_ReturnsAnErrorRatherThanGarbage()
    {
        var text = await server.CallAsync("xaml_outline", new() { ["path"] = "src/Fixture.Trading/Order.cs" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageList_OnAMissingProject_ReturnsAnErrorWithARemedy()
    {
        var text = await server.CallAsync("package_list", new() { ["project"] = "src/Nope/Nope.csproj" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnloadWorkspace_ForAPathThatIsNotLoaded_SaysSoWithoutFailing()
    {
        var text = await server.CallAsync("unload_workspace", new() { ["path"] = "C:/nope/nope.slnx" });

        Assert.Contains("not loaded", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageAdd_WithAnEmptyPackage_IsRefusedAndWritesNothingOutsideTheWorkspace()
    {
        var central = Path.Combine(TerseServerFixture.RepositoryRoot, "Directory.Packages.props");
        var before = await File.ReadAllBytesAsync(central, TestContext.Current.CancellationToken);

        var text = await server.CallAsync("package_add", new()
        {
            ["project"] = string.Empty,
            ["package"] = string.Empty,
            ["version"] = string.Empty,
        });

        var after = await File.ReadAllBytesAsync(central, TestContext.Current.CancellationToken);

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.True(before.AsSpan().SequenceEqual(after), "the repository Directory.Packages.props was modified");
    }

    [Fact]
    public async Task PackageAdd_ForAProjectOutsideTheWorkspace_NeverReachesItsDirectoryPackagesProps()
    {
        var text = await server.CallAsync("package_add", new()
        {
            ["project"] = "../../src/TerseSharp.Core/TerseSharp.Core.csproj",
            ["package"] = "Serilog",
            ["version"] = "1.0.0",
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionAddProject_WithABlankPath_IsRefusedAndLeavesTheSolutionAlone()
    {
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");
        var before = await File.ReadAllBytesAsync(solution, TestContext.Current.CancellationToken);

        var text = await server.CallAsync("solution_add_project", new() { ["project"] = string.Empty });

        var after = await File.ReadAllBytesAsync(solution, TestContext.Current.CancellationToken);

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.True(before.AsSpan().SequenceEqual(after), "the fixture solution was modified");
    }

    [Fact]
    public async Task SolutionAddProject_WithSomethingThatIsNotAProject_IsRefused()
    {
        var text = await server.CallAsync("solution_add_project", new() { ["project"] = "appsettings.json" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageAdd_ForARealProject_NeverReachesADirectoryPackagesPropsAboveTheWorkspace()
    {
        var central = Path.Combine(TerseServerFixture.RepositoryRoot, "Directory.Packages.props");
        var before = await File.ReadAllBytesAsync(central, TestContext.Current.CancellationToken);

        var text = await server.CallAsync("package_add", new()
        {
            ["project"] = "src/Fixture.Trading/Fixture.Trading.csproj",
            ["package"] = "Serilog",
            ["version"] = "9.9.9",
        });

        var after = await File.ReadAllBytesAsync(central, TestContext.Current.CancellationToken);

        Assert.True(before.AsSpan().SequenceEqual(after), "the repository Directory.Packages.props was modified");
        Assert.Contains("above the workspace root", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageList_OutsideTheWorkspace_IsRefusedRatherThanProbingTheFilesystem()
    {
        var text = await server.CallAsync("package_list", new()
        {
            ["project"] = "../../src/TerseSharp.Core/TerseSharp.Core.csproj",
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectProperties_OutsideTheWorkspace_IsRefused()
    {
        var text = await server.CallAsync("project_properties", new()
        {
            ["project"] = "../../src/TerseSharp.Core/TerseSharp.Core.csproj",
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_ForAProjectOutsideTheWorkspace_IsRefusedBeforeSpawningAnything()
    {
        var text = await server.CallAsync("build", new()
        {
            ["project"] = "../../src/TerseSharp.Core/TerseSharp.Core.csproj",
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithBothATestAndAFilter_IsRefused()
    {
        var text = await server.CallAsync("run_tests", new()
        {
            ["test"] = "Some.Test",
            ["filter"] = "Category=Fast",
        });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("cannot be combined", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListTests_ForAProjectOutsideTheWorkspace_IsRefused()
    {
        var text = await server.CallAsync("list_tests", new()
        {
            ["project"] = "../../tests/TerseSharp.UnitTests/TerseSharp.UnitTests.csproj",
            ["timeoutSeconds"] = 10,
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_OverAFileOfOneHugeLine_ReportsThatLineOnce()
    {
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "terse-huge.txt");
        await File.WriteAllTextAsync(path, new string('q', 17 * 1024 * 1024), TestContext.Current.CancellationToken);
        try
        {
            await IndexedAsync("terse-huge.txt");

            var text = await server.CallAsync("search_text", new() { ["pattern"] = "qqqq", ["glob"] = "*.txt" });

            Assert.StartsWith("1 matches", text, StringComparison.Ordinal);
            Assert.Contains("terse-huge.txt:1  ", text, StringComparison.Ordinal);
            Assert.DoesNotContain("skipped", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private async Task IndexedAsync(string name)
    {
        var elapsed = Stopwatch.StartNew();
        var listing = string.Empty;

        while (elapsed.Elapsed < IndexBudget)
        {
            listing = await server.CallAsync("find_files", new() { ["glob"] = "*.txt" });

            if (listing.Contains(name, StringComparison.Ordinal))
                return;

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Fail(string.Create(
            CultureInfo.InvariantCulture,
            $"'{name}' never reached the workspace file index within {elapsed.Elapsed.TotalSeconds:F0}s of a {IndexBudget.TotalSeconds:F0}s budget; find_files last answered: {listing}"));
    }

    [Fact]
    public async Task ReplaceSymbol_WithAnArrayEntryThatCannotConvert_NamesTheArrayParameterAndQuotesTheOffendingText()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["declarations"] = new object[] { 17 },
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("declarations is the array parameter that failed to bind", text, StringComparison.Ordinal);
        Assert.Contains("falls near:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithTwoArrayParametersBothLongerThanTheOffset_NeverAssertsAnOffsetItCannotAttribute()
    {
        var padding = new string('x', 200);

        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Add", padding },
            ["declarations"] = new object[] { padding, 17 },
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.DoesNotContain("symbolIds is an array parameter", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("format", "pathe", "path")]
    [InlineData("cleanup", "fixx", "fix")]
    [InlineData("edit_text", "find", "oldText")]
    [InlineData("list_tests", "contain", "contains")]
    public async Task ARejectedParameterName_NamesTheAcceptedOneItMeant(string tool, string passed, string expected)
    {
        var text = await server.CallAsync(tool, new() { [passed] = "x" });

        Assert.Contains("unrecognized " + passed, text, StringComparison.Ordinal);
        Assert.Contains("did you mean", text, StringComparison.Ordinal);
        Assert.Contains(passed + " -> " + expected, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithAWorkspaceHintNamingAnUnloadedDirectory_NamesLoadWorkspaceForItsSolution()
    {
        var unloaded = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i750-" + Guid.NewGuid().ToString("N"))).FullName;
        var solution = Path.Combine(unloaded, "Probe.slnx");
        await File.WriteAllTextAsync(solution, "<Solution />", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("get_symbol_source", new() { ["symbol"] = "OrderService", ["workspace"] = unloaded });

            Assert.StartsWith("ERROR WorkspaceNotFound", text, StringComparison.Ordinal);
            Assert.Contains("load_workspace path=" + solution + " loads it", text, StringComparison.Ordinal);
            Assert.Contains("without a load with root=" + unloaded + "; loaded: ", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(unloaded);
        }
    }

    [Fact]
    public async Task Build_ForAnExistingProjectFileOutsideTheWorkspace_NamesLoadWorkspaceAndTheWorkspaceToPassNext()
    {
        var outside = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "terse-i751-" + Guid.NewGuid().ToString("N"))).FullName;
        var project = Path.Combine(outside, "Probe.csproj");
        await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("build", new() { ["project"] = project });

            Assert.StartsWith("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
            Assert.Contains("remedy: load_workspace path=" + project + " loads it; then pass workspace=Probe to build, run_tests, list_tests or clean", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(outside);
        }
    }

    [Theory]
    [InlineData("replace_symbol", "symbols", true, "symbolIds")]
    [InlineData("replace_symbol", "symbols", false, "symbol")]
    [InlineData("search_symbols", "querys", true, "queries")]
    [InlineData("edit_text", "oldTex", false, "oldText")]
    public async Task ARejectedParameterName_IsSteeredToAParameterOfTheArgumentsOwnKind(string tool, string passed, bool asArray, string expected)
    {
        var text = await server.CallAsync(tool, new() { [passed] = asArray ? new[] { "OrderService" } : (object)"OrderService" });

        Assert.Contains("unrecognized " + passed, text, StringComparison.Ordinal);
        Assert.Contains(passed + " -> " + expected + "?", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithAnArrayParameterSentAsAStringHoldingAnArray_AnswersAsIfTheArrayWasSent()
    {
        await server.CallAsync("get_type_outline", new() { ["symbolIds"] = new[] { "OrderService" } });

        var expected = await server.CallAsync("get_type_outline", new() { ["symbolIds"] = new[] { "OrderService" } });
        var declared = await server.CallAsync("get_type_outline", new() { ["symbolIds"] = "[\"OrderService\"]" });
        var aliased = await server.CallAsync("get_type_outline", new() { ["symbols"] = "[\"OrderService\"]" });

        Assert.Contains("Submit", expected, StringComparison.Ordinal);
        Assert.Equal(expected, declared);
        Assert.Equal(expected, aliased);
    }

    [Fact]
    public async Task GetTypeOutline_WithAnArrayParameterSentAsAStringThatIsNoArray_NamesTheParameterAndAsksForAJsonArray()
    {
        var plain = await server.CallAsync("get_type_outline", new() { ["symbolIds"] = "OrderService" });
        var malformed = await server.CallAsync("get_type_outline", new() { ["symbols"] = "[OrderService]" });

        Assert.Contains("ERROR InvalidArgument", plain, StringComparison.Ordinal);
        Assert.Contains("symbolIds was sent as a string - pass a JSON array", plain, StringComparison.Ordinal);
        Assert.Contains("remedy:", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("JsonException", plain, StringComparison.Ordinal);
        Assert.Contains("symbolIds was sent as a string - pass a JSON array", malformed, StringComparison.Ordinal);
    }
}
