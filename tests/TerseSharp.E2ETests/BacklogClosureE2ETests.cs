
using ModelContextProtocol.Protocol;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class BacklogClosureE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task ReadText_WithTail_ReturnsTheLastLinesOnly()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderSide.cs",
            ["tail"] = 2,
        });

        Assert.StartsWith("2 lines", text, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        Assert.Contains("OrderSubmitted", text, StringComparison.Ordinal);
        Assert.DoesNotContain("namespace Fixture.Trading", text, StringComparison.Ordinal);
        Assert.DoesNotContain("public enum OrderSide", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WhenTheToolClipsTheRead_NamesTheLineToContinueFrom()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["maxLines"] = 3,
        });

        Assert.Contains("next: startLine=4 (total=", text, StringComparison.Ordinal);
        Assert.Contains("outline: get_file_outline path=src/Fixture.Trading/OrderBook.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithACallerChosenRange_AddsNoContinuationSteer()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = 2,
            ["endLine"] = 3,
        });

        Assert.DoesNotContain("next: startLine=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithContext_ReturnsTheSurroundingLinesIndented()
    {
        var bare = await server.CallAsync("search_text", new() { ["query"] = "class OrderBook", ["glob"] = "**/*.cs" });
        var withContext = await server.CallAsync("search_text", new()
        {
            ["query"] = "class OrderBook",
            ["glob"] = "**/*.cs",
            ["context"] = 2,
        });

        Assert.True(withContext.Split('\n').Length > bare.Split('\n').Length, withContext);
        Assert.Contains("\n    ", withContext, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithoutContext_IsByteIdenticalToTheOldAnswer()
    {
        var bare = await server.CallAsync("search_text", new() { ["query"] = "OrderBook", ["glob"] = "**/*.cs" });
        var explicitZero = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderBook",
            ["glob"] = "**/*.cs",
            ["context"] = 0,
        });

        Assert.Equal(bare, explicitZero);
    }

    [Fact]
    public async Task SearchText_WithUnique_CollapsesRepeatedLinesIntoOneRecord()
    {
        var every = await server.CallAsync("search_text", new() { ["query"] = "namespace Fixture", ["glob"] = "**/*.cs" });
        var collapsed = await server.CallAsync("search_text", new()
        {
            ["query"] = "namespace Fixture",
            ["glob"] = "**/*.cs",
            ["unique"] = true,
        });

        var everyRecords = every.Split('\n').Count(line => line.Contains(".cs:", StringComparison.Ordinal));
        var collapsedRecords = collapsed.Split('\n').Count(line => line.Contains(".cs:", StringComparison.Ordinal));

        Assert.True(everyRecords > collapsedRecords, $"{everyRecords} -> {collapsedRecords}\n{collapsed}");
        Assert.Contains("  x", collapsed, StringComparison.Ordinal);
        Assert.Contains("unique:", collapsed, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", collapsed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithSeveralIds_AnswersOnceAndNamesTheIdItCouldNotResolve()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Add", "Fixture.Trading.NoSuchMember" },
        });

        Assert.Contains("2 symbols", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED Fixture.Trading.NoSuchMember", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EverySymbolTool_AcceptsTheSymbolAliasInsteadOfSymbolId()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbol"] = "OrderBook.Add" });
        var usages = await server.CallAsync("find_usages", new() { ["symbol"] = "T:Fixture.Trading.OrderBook" });

        Assert.DoesNotContain("ERROR", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", usages, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithNeitherIdNorAlias_NamesTheMissingArgument()
    {
        var text = await server.CallAsync("get_symbol_source", []);

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("symbolId", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_OnAnEnum_AddsTheEnumMember()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderSide",
            ["declaration"] = "Hold",
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Contains("Hold", text, StringComparison.Ordinal);
        Assert.DoesNotContain("not a type declaration", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_OnAnEnumMember_RewritesThatMember()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "F:Fixture.Trading.OrderSide.Sell",
            ["declaration"] = "Sell = 7",
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Contains("Sell = 7", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAFileSectionPathAppendsANamespaceLevelType()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["path"] = "src/Fixture.Trading/OrderSide.cs",
            ["declaration"] = "public sealed record OrderTag(string Value);",
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Contains("OrderTag", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithDelete_RemovesAFileAndIsRefusedOnCSharpWithoutForce()
    {
        var refused = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderSide.cs",
            ["delete"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR", refused, StringComparison.Ordinal);

        var missing = await server.CallAsync("write_text", new()
        {
            ["path"] = "terse-no-such-file.txt",
            ["delete"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR DocumentNotFound", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_PrintsThePathBesideEveryProject()
    {
        var text = await server.CallAsync("list_projects", []);

        Assert.Contains("Fixture.Trading", text, StringComparison.Ordinal);
        Assert.Contains(".csproj", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkspaceStatus_ReportsMappedAnalyzersWithoutUnloading()
    {
        var text = await server.CallAsync("workspace_status", new() { ["verbose"] = true });

        Assert.Contains("mapped=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildAndRunTests_AdvertiseConfigurationAndTargetFramework()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        foreach (var name in new[] { "build", "run_tests", "rerun_failed", "list_tests" })
        {
            var schema = tools.Single(tool => tool.Name == name).JsonSchema.GetProperty("properties");

            Assert.True(schema.TryGetProperty("configuration", out _), name + " has no configuration");
            Assert.True(schema.TryGetProperty("targetFramework", out _), name + " has no targetFramework");
        }
    }

    [Fact]
    public async Task SearchText_WithAnAbsoluteRoot_SearchesOutsideTheWorkspaceAndSaysSo()
    {
        var outside = Path.GetDirectoryName(TerseServerFixture.FixtureRoot)!;
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "FixtureSolution",
            ["root"] = outside,
            ["glob"] = "**/*.slnx",
        });

        Assert.Contains("outside-workspace", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithARelativeRoot_IsRefusedWithARemedy()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "anything",
            ["root"] = "../not-absolute",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithARootThatDoesNotExist_SaysSoInsteadOfAnsweringZero()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "anything",
            ["root"] = Path.Combine(Path.GetTempPath(), "terse-no-such-directory-9d2f"),
        });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithMaxChars_BoundsAFileWhoseLinesAreTooLongForMaxLines()
    {
        var whole = await server.CallAsync("read_text", new() { ["path"] = "wide-lines.json" });
        var bounded = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-lines.json",
            ["maxChars"] = 200,
        });

        Assert.DoesNotContain("next: startLine=", whole, StringComparison.Ordinal);
        Assert.True(bounded.Length < whole.Length / 2, bounded);
        Assert.Contains("chars)", bounded, StringComparison.Ordinal);
        Assert.Contains("next: startLine=", bounded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WhenTheClipLandsMidLine_SaysSoAndNeverSteersBackToThatLine()
    {
        var bounded = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-lines.json",
            ["startLine"] = 3,
            ["maxChars"] = 200,
        });

        Assert.Contains("line 3 was cut mid-way", bounded, StringComparison.Ordinal);
        Assert.DoesNotContain("next: startLine=3 ", bounded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WhenTheCutLandsOnTheLastLine_StillSaysTheLineWasCut()
    {
        var bounded = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-lines.json",
            ["startLine"] = 3,
            ["endLine"] = 3,
            ["maxChars"] = 200,
        });

        Assert.StartsWith("1 lines", bounded, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", bounded, StringComparison.Ordinal);
        Assert.Contains("line 3 was cut mid-way", bounded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithASectionAndMaxChars_HonoursTheCharacterBudget()
    {
        var whole = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["section"] = "## Wide",
        });
        var bounded = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["section"] = "## Wide",
            ["maxChars"] = 200,
        });

        Assert.DoesNotContain("ERROR", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", bounded, StringComparison.Ordinal);
        Assert.True(whole.Length > 3000, whole.Length.ToString(CultureInfo.InvariantCulture));
        Assert.True(bounded.Length < 600, bounded);
        Assert.Contains("was cut mid-way", bounded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithACallerChosenRange_CountsWhatArrivedInsteadOfClaimingTruncation()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = 2,
            ["endLine"] = 3,
        });

        Assert.StartsWith("2 lines", text, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithACompleteSection_NeverCallsItTruncated()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["section"] = "## Wide",
        });

        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithSeveralPaths_AnswersThemAllInOneResponseUnderTheirOwnPathLines()
    {
        string[] paths = ["wide-lines.json", "src/Fixture.Trading/Views/OrderView.xaml", "src/Fixture.Trading/Pages/Index.cshtml"];
        var batched = await server.CallAsync("read_text", new() { ["paths"] = paths, ["maxLines"] = 5 });
        var separate = 0;

        foreach (var path in paths)
            separate += ToolCensus.Tokens(await server.CallAsync("read_text", new() { ["path"] = path, ["maxLines"] = 5 }));

        Assert.StartsWith("3 files", batched, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT_FOUND", batched, StringComparison.Ordinal);
        Assert.All(paths, path => Assert.Contains(path, batched, StringComparison.Ordinal));
        Assert.True(
            ToolCensus.Tokens(batched) <= separate + 40,
            string.Create(CultureInfo.InvariantCulture, $"batched={ToolCensus.Tokens(batched)} separate={separate}\n{batched}"));
    }

    [Fact]
    public async Task ReadText_WithAPathThatDoesNotResolve_ReportsItInlineInsteadOfFailingTheCall()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "wide-lines.json", "no/such/file.json" },
            ["maxLines"] = 3,
        });

        Assert.StartsWith("2 files", text, StringComparison.Ordinal);
        Assert.Contains("NOT_FOUND no/such/file.json", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.Contains("\"first\": \"short\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithABlankPathEntry_IsRefusedByName_AndAnEleventhEntryIsNamedInNextRatherThanRefused()
    {
        var blank = await server.CallAsync("read_text", new() { ["paths"] = new[] { "package.json", "" } });
        var lateBlank = await server.CallAsync("read_text", new() { ["paths"] = Enumerable.Repeat("package.json", 10).Append("").ToArray() });
        var many = await server.CallAsync("read_text", new()
        {
            ["path"] = "package.json",
            ["paths"] = Enumerable.Repeat("package.json", 9).Append("appsettings.json").ToArray(),
        });

        Assert.Contains("'paths' carries a blank entry", blank, StringComparison.Ordinal);
        Assert.Contains("'paths' carries a blank entry", lateBlank, StringComparison.Ordinal);
        Assert.StartsWith("10 files", many, StringComparison.Ordinal);
        Assert.Contains("\nPARTIAL 10 of 11 paths answered, 10 per call", many, StringComparison.Ordinal);
        Assert.Contains("\nnext: read_text paths=[\"appsettings.json\"]", many, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithSeveralPaths_SharesOneMaxCharsBudgetAndNamesTheEntryItClipped()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "wide-lines.json", "package.json" },
            ["maxChars"] = 200,
        });

        Assert.Contains("the shared maxChars budget ran out at", text, StringComparison.Ordinal);
        Assert.Contains("wide-lines.json", text, StringComparison.Ordinal);
        Assert.True(text.Length < 2000, string.Create(CultureInfo.InvariantCulture, $"{text.Length} characters for a 200-character budget"));
    }

    [Fact]
    public async Task ReadText_WithNeitherPathNorPaths_NamesBothInsteadOfReadingNothing()
    {
        var text = await server.CallAsync("read_text", []);

        Assert.Contains("path", text, StringComparison.Ordinal);
        Assert.Contains("paths", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithAPathPerEntry_EditsSeveralFilesInOneCallAndAnswersOneLinePerFile()
    {
        var first = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "multi-a.json");
        var second = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "multi-b.json");

        await File.WriteAllTextAsync(first, "{ \"probe\": 1 }", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(second, "{ \"probe\": 1 }", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/multi-a.json",
                ["edits"] = new object[]
                {
                new Dictionary<string, object?> { ["oldText"] = "1", ["newText"] = "2" },
                new Dictionary<string, object?> { ["oldText"] = "1", ["newText"] = "3", ["path"] = "src/Fixture.Trading/multi-b.json" },
                },
            });

            Assert.Equal(
                "multi-a.json  changedLines=1  edits=1/1\nmulti-b.json  changedLines=1  edits=1/1",
                text);

            Assert.Equal("{ \"probe\": 2 }", await File.ReadAllTextAsync(first, TestContext.Current.CancellationToken));
            Assert.Equal("{ \"probe\": 3 }", await File.ReadAllTextAsync(second, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }

    [Fact]
    public async Task EditText_WithAnOccurrencePastTheCap_IsNeverReplayedOnARecountedOrdinal()
    {
        const string Probe = "terse-cap-ordinal-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = string.Concat(Enumerable.Repeat("row\n", 60)) });
        try
        {
            var many = Enumerable
                .Range(1, 26)
                .Select(index => (object)new Dictionary<string, object?> { ["oldText"] = "row", ["newText"] = "cell", ["occurrence"] = index })
                .ToArray();
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = many });
            var token = applied.Split('\n')[^1].TrimEnd('\r')["retryWith=".Length..];
            var refused = await server.CallAsync("edit_text", new() { ["retryWith"] = token });
            var landed = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["occurrence"] = 1 });
            var after = await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), TestContext.Current.CancellationToken);

            Assert.Contains("held edit 1 picked its match with an occurrence= counted before the other edits landed", refused, StringComparison.Ordinal);
            Assert.Contains("remedy:", refused, StringComparison.Ordinal);
            Assert.Contains("edits=1/1", landed, StringComparison.Ordinal);
            Assert.Equal(string.Concat(Enumerable.Repeat("cell\n", 26)) + string.Concat(Enumerable.Repeat("row\n", 34)), after.ReplaceLineEndings("\n"));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithElevenEntriesForOneFile_AppliesThemAsOneWriteInsteadOfRefusing()
    {
        const string Probe = "terse-edit-cap-probe.md";
        var lines = Enumerable.Range(1, 11).Select(index => string.Create(CultureInfo.InvariantCulture, $"line-{index:00}")).ToArray();

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = string.Join('\n', lines) + "\n" });
        try
        {
            var edits = lines.Select(line => new Dictionary<string, object?> { ["oldText"] = line, ["newText"] = line + "-edited" }).ToArray();
            var text = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = edits });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.DoesNotContain("per file", text, StringComparison.Ordinal);
            Assert.Contains("line-01-edited", after, StringComparison.Ordinal);
            Assert.Contains("line-11-edited", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_WithSeveralFiles_WritesThemAllAndAnswersOneLinePerFile()
    {
        var first = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "batch-a.json");
        var second = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "batch-b.json");

        try
        {
            var text = await server.CallAsync("write_text", new()
            {
                ["files"] = new object[]
                {
                new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/batch-a.json", ["content"] = "{ \"a\": 1 }" },
                new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/batch-b.json", ["content"] = "{ \"b\": 2 }" },
                },
            });

            Assert.Equal("batch-a.json  changedLines=1\nbatch-b.json  changedLines=1", text);
            Assert.Equal("{ \"a\": 1 }", await File.ReadAllTextAsync(first, TestContext.Current.CancellationToken));
            Assert.Equal("{ \"b\": 2 }", await File.ReadAllTextAsync(second, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }

    [Fact]
    public async Task WriteText_WithTwoInterdependentCSharpFiles_LandsThemUnderOneCompileGate()
    {
        var callee = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "GateCallee.cs");
        var caller = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "GateCaller.cs");

        var arguments = new Dictionary<string, object?>
        {
            ["force"] = true,
            ["files"] = new object[]
            {
            new Dictionary<string, object?>
            {
                ["path"] = "src/Fixture.Trading/GateCaller.cs",
                ["content"] = "namespace Fixture.Trading;\n\npublic static class GateCaller\n{\n    public static int Call() => GateCallee.Answer();\n}\n",
            },
            new Dictionary<string, object?>
            {
                ["path"] = "src/Fixture.Trading/GateCallee.cs",
                ["content"] = "namespace Fixture.Trading;\n\npublic static class GateCallee\n{\n    public static int Answer() => 42;\n}\n",
            },
            },
        };

        try
        {
            var text = "";

            for (var attempt = 0; attempt < 3; attempt++)
            {
                text = await server.CallAsync("write_text", [with(arguments)]);

                if (!text.StartsWith("ERROR Transient", StringComparison.Ordinal))
                    break;

                File.Delete(callee);
                File.Delete(caller);

                await Task.Delay(500, TestContext.Current.CancellationToken);
            }

            Assert.False(text.Contains("ERROR", StringComparison.Ordinal), "write_text answered an error, in full: " + text);
            Assert.Contains("GateCaller.cs", text, StringComparison.Ordinal);
            Assert.Contains("GateCallee.cs", text, StringComparison.Ordinal);
            Assert.True(File.Exists(callee));
            Assert.True(File.Exists(caller));
        }
        finally
        {
            File.Delete(callee);
            File.Delete(caller);
        }
    }

    [Fact]
    public async Task WriteText_WithFilesAndATopLevelSectionPathIsRefusedRatherThanDroppingOne()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/batch-a.json",
            ["files"] = new object[] { new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/batch-b.json", ["content"] = "{}" } },
        });

        Assert.Contains("would have been silently dropped", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithNeitherPathNorFiles_NamesBoth()
    {
        var text = await server.CallAsync("write_text", []);

        Assert.Contains("path", text, StringComparison.Ordinal);
        Assert.Contains("files", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithSeveralProjects_RunsThemAllUnderOneVerdictLine()
    {
        var batched = await StartedAsync("SelectionSolution");

        try
        {
            var once = await batched.CallAsync(
                "run_tests",
                new() { ["project"] = "Selection.Core.Tests", ["timeoutSeconds"] = 300 },
                TestContext.Current.CancellationToken);

            var several = await batched.CallAsync(
                "run_tests",
                new() { ["projects"] = new[] { "Selection.Core.Tests", "Selection.Other.Tests" }, ["timeoutSeconds"] = 300 },
                TestContext.Current.CancellationToken);

            Assert.StartsWith("run_tests PASSED", once, StringComparison.Ordinal);
            Assert.StartsWith("run_tests PASSED", several, StringComparison.Ordinal);
            Assert.Contains("total=1", once, StringComparison.Ordinal);
            Assert.Contains("total=2", several, StringComparison.Ordinal);
            Assert.Contains("Selection.Core.Tests:1", several, StringComparison.Ordinal);
            Assert.Contains("Selection.Other.Tests:1", several, StringComparison.Ordinal);
            Assert.DoesNotContain("timed out", several, StringComparison.Ordinal);
        }
        finally
        {
            await batched.StopAsync();
        }
    }

    [Fact]
    public async Task RunTests_WithProjectsAndProject_IsRefusedRatherThanDroppingOne()
    {
        var text = await server.CallAsync("run_tests", new()
        {
            ["project"] = "Fixture.Trading.Tests",
            ["projects"] = new[] { "Fixture.Trading.Tests" },
        });

        Assert.Contains("would have been silently dropped", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAProjectNameThatMatchesNothing_NamesTheClosestInsteadOfRunningNothing()
    {
        var text = await server.CallAsync("run_tests", new() { ["projects"] = new[] { "Fixture.Trading.Tests", "Nope.Tests" } });

        Assert.Contains("ProjectNotFound", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithABlankProjectEntry_IsRefusedByName()
    {
        var text = await server.CallAsync("run_tests", new() { ["projects"] = new[] { "Fixture.Trading.Tests", "" } });

        Assert.Contains("'projects' carries a blank entry", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithSeveralPaths_OutlinesThemAllInOneResponse()
    {
        string[] paths = ["src/Fixture.Trading/OrderService.cs", "src/Fixture.Trading/OrderBook.cs", "src/Fixture.Trading/OrderSide.cs"];
        var batched = await server.CallAsync("get_file_outline", new() { ["paths"] = paths });
        var separate = 0;

        foreach (var path in paths)
            separate += ToolCensus.Tokens(await server.CallAsync("get_file_outline", new() { ["path"] = path }));

        Assert.StartsWith("3 files", batched, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT_FOUND", batched, StringComparison.Ordinal);
        Assert.All(paths, path => Assert.Contains(path, batched, StringComparison.Ordinal));
        Assert.True(
            ToolCensus.Tokens(batched) <= separate + (20 * paths.Length),
            string.Create(CultureInfo.InvariantCulture, $"batched={ToolCensus.Tokens(batched)} separate={separate} over {paths.Length} files"));
    }

    [Fact]
    public async Task GetFileOutline_WithAPathThatDoesNotResolve_ReportsItInlineInsteadOfFailingTheCall()
    {
        var text = await server.CallAsync("get_file_outline", new()
        {
            ["paths"] = new[] { "src/Fixture.Trading/OrderSide.cs", "src/Fixture.Trading/NoSuchType.cs" },
        });

        Assert.StartsWith("1/2 files", text, StringComparison.Ordinal);
        Assert.Contains("NOT_FOUND src/Fixture.Trading/NoSuchType.cs", text, StringComparison.Ordinal);
        Assert.Contains("OrderSide", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithContains_KeepsTheMatchingMembersAndSaysHowManyItDropped()
    {
        var whole = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderBook.cs" });
        var filtered = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["contains"] = "Total",
        });

        Assert.Contains("TotalVolume", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderBook.Add", filtered, StringComparison.Ordinal);
        Assert.Contains(" of ", filtered, StringComparison.Ordinal);
        Assert.Contains(" members", filtered, StringComparison.Ordinal);
        Assert.True(
            ToolCensus.Tokens(filtered) * 2 < ToolCensus.Tokens(whole),
            string.Create(CultureInfo.InvariantCulture, $"filtered={ToolCensus.Tokens(filtered)} whole={ToolCensus.Tokens(whole)}\n{filtered}"));
    }

    [Fact]
    public async Task GetTypeOutline_WithContains_KeepsTheMatchingMembersOnly()
    {
        var text = await server.CallAsync("get_type_outline", new()
        {
            ["symbolId"] = "T:Fixture.Trading.OrderBook",
            ["contains"] = "Total",
        });

        Assert.Contains("TotalVolume", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderBook.Add", text, StringComparison.Ordinal);
        Assert.Contains(" members", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiffText_WithSeveralPaths_ScopesOneDiffToThemAll()
    {
        var scoped = await server.CallAsync("diff_text", new()
        {
            ["paths"] = new[] { "src", "tests" },
            ["baseRef"] = "HEAD",
            ["maxLines"] = 20,
        });

        var refused = await server.CallAsync("diff_text", new() { ["paths"] = new[] { "src", "" } });

        Assert.DoesNotContain("ERROR", scoped, StringComparison.Ordinal);
        Assert.Contains("lines", scoped, StringComparison.Ordinal);
        Assert.Contains("'paths' carries a blank entry", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithANameThatIsBothATypeAndAMember_ResolvesTheTypeInsteadOfRefusing()
    {
        var added = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "OrderSide",
            ["declaration"] = "Hold",
            ["dryRun"] = true,
        });

        var read = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderSide" });

        Assert.DoesNotContain("AmbiguousSymbol", added, StringComparison.Ordinal);
        Assert.Contains("Hold", added, StringComparison.Ordinal);
        Assert.Contains("AmbiguousSymbol", read, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithANameNoTypeCarries_SaysSoAndCountsTheNonTypeMatches()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "Flip",
            ["declaration"] = "public int Extra { get; }",
            ["dryRun"] = true,
        });

        Assert.Contains("names no type", text, StringComparison.Ordinal);
        Assert.Contains("non-type symbol(s) also match this name", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecondConsecutiveCallOfTheSameTool_CarriesTheImperativeSteerThatNamesItsPluralParameter()
    {
        await server.CallAsync("workspace_status", []);

        var first = await server.CallRawAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs" });
        var second = await server.CallRawAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/Order.cs" });
        var batched = await server.CallRawAsync("get_file_outline", new() { ["paths"] = new[] { "src/Fixture.Trading/OrderSide.cs" } });

        Assert.DoesNotContain("calls in a row", first, StringComparison.Ordinal);
        Assert.Contains(
            "2 get_file_outline calls in a row - these are ONE call: paths=[\"src/Fixture.Trading/OrderSide.cs\", \"src/Fixture.Trading/Order.cs\"]",
            second,
            StringComparison.Ordinal);
        Assert.DoesNotContain("calls in a row", batched, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSuiteAttributesItsOwnWallClockToServerStartsAndToolCalls()
    {
        await server.CallAsync("workspace_status", []);

        var report = E2ETelemetry.Report();

        TestContext.Current.TestOutputHelper?.WriteLine(report);

        Assert.Contains("starts=", report, StringComparison.Ordinal);
        Assert.Contains("startMs=", report, StringComparison.Ordinal);
        Assert.Contains("callMs=", report, StringComparison.Ordinal);
        Assert.True(E2ETelemetry.Starts > 0, report);
        Assert.True(E2ETelemetry.Calls > 0, report);
    }

    [Fact]
    public async Task ReplaceSymbol_WithADeclarationReadBackFromGetSymbolSource_ChangesNothing()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderBook.For" });
        var body = source
            .Split('\n')
            .SkipWhile(line => !line.StartsWith("public", StringComparison.Ordinal))
            .TakeWhile(line => !line.StartsWith("compilations=", StringComparison.Ordinal))
            .ToArray();

        var declaration = string.Join('\n', body).TrimEnd('\n');

        var diff = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderBook.For",
            ["declaration"] = declaration,
            ["dryRun"] = true,
        });

        Assert.StartsWith("public IReadOnlyList<Order> For", declaration, StringComparison.Ordinal);
        Assert.Contains("\n    bySymbol.TryGetValue", declaration, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", diff, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", diff, StringComparison.Ordinal);
        Assert.Contains("0 files changed", diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithTwoExistingDocuments_RunsOneCompileGateOverBothInsteadOfOnePerFile()
    {
        var caller = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["verbose"] = true });

        Assert.DoesNotContain("ERROR", caller, StringComparison.Ordinal);

        var text = await server.CallAsync("write_text", new()
        {
            ["force"] = true,
            ["dryRun"] = true,
            ["files"] = new object[]
            {
            new Dictionary<string, object?>
            {
                ["path"] = "src/Fixture.Trading/SideHolder.cs",
                ["content"] = "namespace Fixture.Trading;\n\npublic sealed class SideHolder\n{\n    public OrderSide OrderSide { get; init; }\n\n    public OrderSide Flip() => OrderSide is OrderSide.Buy ? OrderSide.Sell : OrderSide.Buy;\n\n    public string Describe() => SideNames.Of(OrderSide);\n}\n",
            },
            new Dictionary<string, object?>
            {
                ["path"] = "src/Fixture.Trading/OrderSide.cs",
                ["content"] = "namespace Fixture.Trading;\n\npublic enum OrderSide\n{\n    Buy,\n    Sell,\n}\n\npublic static class SideNames\n{\n    public static string Of(OrderSide side) => side.ToString();\n}\n",
            },
            },
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("SideHolder.cs", text, StringComparison.Ordinal);
        Assert.Contains("OrderSide.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WhenOneFileOfTheBatchBreaksTheBuild_RollsBackTheWholeBatch()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["force"] = true,
            ["dryRun"] = true,
            ["files"] = new object[]
            {
            new Dictionary<string, object?>
            {
                ["path"] = "src/Fixture.Trading/SideHolder.cs",
                ["content"] = "namespace Fixture.Trading;\n\npublic sealed class SideHolder\n{\n    public OrderSide OrderSide { get; init; }\n\n    public string Describe() => NothingDeclaresThis.Of(OrderSide);\n}\n",
            },
            },
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("SideHolder.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithMoreProjectsThanOneCallTakes_IsRefusedByName()
    {
        var text = await server.CallAsync("run_tests", new()
        {
            ["projects"] = Enumerable.Repeat("Fixture.Trading.Tests", 11).ToArray(),
        });

        Assert.Contains("11 entries, at most 10 run in one call", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithAnEmptyContentEntry_IsRefusedExactlyLikeTheSingleFileWrite()
    {
        var batch = await server.CallAsync("write_text", new()
        {
            ["files"] = new object[]
            {
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/batch-a.json", ["content"] = "{}" },
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/Fixture.Trading.csproj", ["content"] = "" },
            },
        });

        var allowed = await server.CallAsync("write_text", new()
        {
            ["allowEmpty"] = true,
            ["dryRun"] = true,
            ["files"] = new object[]
            {
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/Fixture.Trading.csproj", ["content"] = "" },
            },
        });

        Assert.Contains("entry 2", batch, StringComparison.Ordinal);
        Assert.Contains("is empty, which would truncate the file", batch, StringComparison.Ordinal);
        Assert.Contains("allowEmpty=true", batch, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", allowed, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "batch-a.json")));
    }

    [Fact]
    public async Task ReadText_WhenEveryPathFitsTheBudget_DoesNotClaimItRanOut()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "wide-lines.json", "src/Fixture.Trading/Views/OrderView.xaml" },
            ["maxLines"] = 2,
        });

        Assert.StartsWith("2 files", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT_FOUND", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FAILED", text, StringComparison.Ordinal);
        Assert.DoesNotContain("the shared maxChars budget ran out", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASteeredResponse_StaysWithinItsBudgetWithTheSteerCounted()
    {
        await server.CallAsync("workspace_status", []);

        var steered = string.Empty;

        for (var call = 0; call < 2; call++)
            steered = await server.CallRawAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs" });

        var bare = ToolCensus.WithoutSteer(steered);

        Assert.Contains("calls in a row", steered, StringComparison.Ordinal);
        Assert.True(
            ToolCensus.Tokens(steered) - ToolCensus.Tokens(bare) <= 20,
            string.Create(CultureInfo.InvariantCulture, $"the steer cost {ToolCensus.Tokens(steered) - ToolCensus.Tokens(bare)} tokens\n{steered}"));
        Assert.True(ToolCensus.Tokens(steered) <= ToolCensus.GlobalTokenCap, steered);
    }

    [Fact]
    public async Task RunTests_WithParallelOne_StopsTheBatchAtTheFirstTimeoutAndNamesWhatProducedNoResults()
    {
        var hanging = await StartedAsync("HangSolution");

        try
        {
            var built = await hanging.CallAsync("build", [], TestContext.Current.CancellationToken);

            var batch = await hanging.CallAsync(
                "run_tests",
                new() { ["projects"] = new[] { "Hang.Tests", "Hang.Second.Tests" }, ["parallel"] = 1, ["noBuild"] = true, ["timeoutSeconds"] = 40 },
                TestContext.Current.CancellationToken);

            var alone = await hanging.CallAsync(
                "run_tests",
                new() { ["project"] = "Hang.Tests", ["noBuild"] = true, ["timeoutSeconds"] = 40 },
                TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", built, StringComparison.Ordinal);
            Assert.DoesNotContain("run_tests PASSED", batch, StringComparison.Ordinal);
            Assert.Contains("the batch stopped at the first project that timed out; 2 of 2 project(s) produced no results", batch, StringComparison.Ordinal);
            Assert.Contains("Hang.Tests", batch, StringComparison.Ordinal);
            Assert.DoesNotContain("Hang.Second.Tests.SecondHangingTests.AlsoNeverFinishes", batch, StringComparison.Ordinal);
            Assert.DoesNotContain("batch", alone, StringComparison.Ordinal);
            Assert.Contains("this run timed out and produced no results", alone, StringComparison.Ordinal);
        }
        finally
        {
            await hanging.StopAsync();
        }
    }

    [Fact]
    public async Task SearchTextAndSearchRegex_OverSeveralFiles_PrintOnlyTheRecordsAndNoPathsLine()
    {
        foreach (var tool in new[] { "search_text", "search_regex" })
        {
            var text = await server.CallAsync(tool, new() { ["query"] = "Submit", ["glob"] = "**/*.cs" });
            var files = text.Split('\n')
                .Where(line => line.Contains(".cs:", StringComparison.Ordinal))
                .Select(line => line[..line.IndexOf(".cs:", StringComparison.Ordinal)])
                .Distinct(StringComparer.Ordinal)
                .Count();

            Assert.True(files >= 2, text);
            Assert.DoesNotContain("\npaths=[", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task FindUsages_AcrossFiles_EndsWithNoPathsArgument()
    {
        var text = await server.CallAsync("find_usages", new() { ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)" });
        var files = text.Split('\n').Count(line => line.Contains("  EXACT ", StringComparison.Ordinal));

        Assert.True(files >= 2, text);
        Assert.DoesNotContain("paths=[", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OfAWholeNarrowCSharpFile_EndsWithNoSymbolIdsLineInEitherForm()
    {
        var outline = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });
        var verbatim = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["verbose"] = true });

        Assert.Contains("OrderService.SubmitTwice", outline, StringComparison.Ordinal);
        Assert.Contains("SubmitTwice(", verbatim, StringComparison.Ordinal);
        Assert.DoesNotContain("\nsymbolIds=[\"", outline, StringComparison.Ordinal);
        Assert.DoesNotContain("\nsymbolIds=[\"", verbatim, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_OverSeveralFiles_NamesEachFileOnceAndPrintsNoPathsLine()
    {
        var files = await server.CallAsync("find_files", new() { ["glob"] = "src/Fixture.Trading/*.cs" });

        Assert.Single(files.Split('\n'), line => line.Contains("OrderBook.cs", StringComparison.Ordinal));
        Assert.Single(files.Split('\n'), line => line.Contains("OrderRouter.cs", StringComparison.Ordinal));
        Assert.DoesNotContain("paths=[", files, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OfANarrowFile_EndsWithAPasteReadySymbolIdsArgument()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        var batch = text.Split('\n').Single(line => line.StartsWith("symbolIds=[", StringComparison.Ordinal));
        var entries = batch["symbolIds=[".Length..^1].Split(',').Select(entry => entry.Trim('"')).ToArray();

        Assert.Contains("OrderService.Submit", entries);
        Assert.Contains("OrderService.SubmitTwice", entries);
        Assert.Contains("OrderService.#ctor", entries);

        var resolved = await server.CallAsync("get_symbol_source", new() { ["symbolIds"] = entries });

        Assert.DoesNotContain("NOT_RESOLVED", resolved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OfAWideFile_OffersContainsRatherThanAnArbitraryTenOfItsMembers()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/ProbeSaturation.cs" });

        Assert.Contains(" members, names only - contains= or all=true for signatures", text, StringComparison.Ordinal);
        Assert.DoesNotContain("symbolIds=[", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkspaceStatus_WithVerbose_CarriesTheDoctorSelfChecksSoDiagnosingTheServerNeedsNoShellOut()
    {
        var quiet = await server.CallAsync("workspace_status", []);
        var loud = await server.CallAsync("workspace_status", new() { ["verbose"] = true });
        var lines = loud.TrimEnd().Split('\n');
        var version = Array.FindIndex(lines, line => line.StartsWith("terse=", StringComparison.Ordinal));

        foreach (var check in new[] { "roslyn:", "assets:", "guard coverage:", "phases:" })
        {
            Assert.Contains(check, loud, StringComparison.Ordinal);
            Assert.DoesNotContain(check, quiet, StringComparison.Ordinal);
            Assert.InRange(Array.FindIndex(lines, line => line.Contains(check, StringComparison.Ordinal)), 0, version - 1);
        }

        Assert.Contains("widest=", loud, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithSectionAndAPlace_WritesInsideTheSectionInsteadOfReplacingIt()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "section-probe.md");

        await File.WriteAllTextAsync(full, "# Title\n\n## Open\n\n- first\n\n## Closed\n\n- done\n", TestContext.Current.CancellationToken);

        try
        {
            await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/section-probe.md",
                ["section"] = "## Open",
                ["place"] = "append",
                ["newText"] = "- last",
            });

            await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/section-probe.md",
                ["section"] = "## Open",
                ["place"] = "prepend",
                ["newText"] = "- zero",
            });

            var after = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

            Assert.Equal(
                "# Title\n\n## Open\n- zero\n\n- first\n- last\n\n## Closed\n\n- done\n",
                after.ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task EditText_WithAPlaceThatIsNotAPlacementOrWithoutASection_IsRefusedRatherThanSilentlyReplacing()
    {
        var unknown = await server.CallAsync("edit_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["section"] = "## Open",
            ["place"] = "after",
            ["newText"] = "x",
            ["dryRun"] = true,
        });

        var loose = await server.CallAsync("edit_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["place"] = "append",
            ["newText"] = "x",
            ["dryRun"] = true,
        });

        Assert.Contains("place=after is not a placement", unknown, StringComparison.Ordinal);
        Assert.Contains("place=append or place=prepend", unknown, StringComparison.Ordinal);
        Assert.Contains("place was passed without a section", loose, StringComparison.Ordinal);
        Assert.Contains("remedy:", loose, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OnACSharpFileThatIsNotADocument_ParsesItFromTextInsteadOfRefusing()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "outline-probe.cs");

        await File.WriteAllTextAsync(
            full,
            "namespace Probe;\n\npublic sealed class Detached\n{\n    public int Answer() => 42;\n}\n",
            TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("get_file_outline", new() { ["path"] = "outline-probe.cs" });

            Assert.Contains("Detached.Answer", text, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC parsed from the file's own text", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task TheFirstCompileGatedEdit_NamesWhatTheGateDidNotCheckAndNeverRepeatsIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken);

        var first = await solution.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["body"] = "return order.Volume > 0 && repository.Submit(order);",
        });

        var second = await solution.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["body"] = "return order.Volume >= 1 && repository.Submit(order);",
        });

        Assert.Contains("gate=semantic", first, StringComparison.Ordinal);
        Assert.Contains("run build once before you push, not after every edit", first, StringComparison.Ordinal);
        Assert.DoesNotContain("gate=semantic", second, StringComparison.Ordinal);
        Assert.Contains("changedLines=", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithATopLevelPlaceAndEdits_IsRefusedRatherThanDroppingThePlacement()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "wide-sections.txt",
            ["place"] = "append",
            ["edits"] = new object[]
            {
            new Dictionary<string, object?> { ["oldText"] = "a", ["newText"] = "b" },
            },
            ["dryRun"] = true,
        });

        Assert.Contains("top-level oldText, newText, section or place", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AVerboseWorkspaceStatus_DoesNotConsumeTheGateNoticeTheNextEditOwes()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken);

        var status = await solution.CallAsync("workspace_status", new() { ["verbose"] = true });

        var edited = await solution.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["body"] = "return order.Volume > 0 && repository.Submit(order);",
        });

        Assert.Contains("phases:", status, StringComparison.Ordinal);
        Assert.DoesNotContain("gate=semantic", status, StringComparison.Ordinal);
        Assert.Contains("gate=semantic", edited, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithDepth_FoldsEverythingBelowTheNthSegmentIntoOneRow()
    {
        var flat = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs" });
        var rolled = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["depth"] = 2 });
        var top = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["depth"] = 1 });
        var counted = flat[..flat.IndexOf('\n', StringComparison.Ordinal)];

        Assert.StartsWith(counted, rolled, StringComparison.Ordinal);
        Assert.StartsWith(counted, top, StringComparison.Ordinal);
        Assert.Contains("src/Fixture.Trading/**  x28 files", rolled, StringComparison.Ordinal);
        Assert.Contains("src/**  x28 files", top, StringComparison.Ordinal);
        Assert.Contains("DeliberateOutcomesTests.cs", rolled, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.cs", rolled, StringComparison.Ordinal);
        Assert.True(rolled.Length * 4 < flat.Length, rolled);
    }

    [Fact]
    public async Task FindFiles_WithANegativeDepth_IsRefusedNamingTheRange()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["depth"] = -1 });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("depth", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WhenNoSourceDeclarationMatches_AnswersFromTheReferencedAssemblies()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "StringBuilder" });

        Assert.Contains("T:System.Text.StringBuilder", text, StringComparison.Ordinal);
        Assert.Contains("from referenced assemblies", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 symbols", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_OnATypeFromAReferencedAssembly_ListsItsMembersInsteadOfFailing()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:System.Text.StringBuilder" });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("Append", text, StringComparison.Ordinal);
        Assert.Contains("metadata - no source", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ByBareName_ResolvesAgainstTheReferencedAssemblies()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "StringBuilder" });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("Append", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_OnAMemberFromAReferencedAssembly_NamesTheAssemblyInsteadOfClaimingItIsMissing()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "M:System.Text.StringBuilder.AppendLine" });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("metadata - no source", text, StringComparison.Ordinal);
        Assert.Contains("get_type_outline", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_OnAMetadataSymbol_NamesTheAssemblyAndVersion()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "T:System.Text.StringBuilder" });

        Assert.Contains("class public StringBuilder", text, StringComparison.Ordinal);
        Assert.DoesNotContain("at - in", text, StringComparison.Ordinal);
        Assert.Contains("in System.Text", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAdvertisedSchemas_CarryNoDefaultKey()
    {
        var surface = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var carrying = surface
            .Where(tool => tool.JsonSchema.GetRawText().Contains("\"default\"", StringComparison.Ordinal))
            .Select(tool => tool.Name)
            .ToArray();

        Assert.NotEmpty(surface);
        Assert.Empty(carrying);
        Assert.Contains(surface, tool => tool.JsonSchema.GetRawText().Contains("\"verbose\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RetryWith_HoldsTheUsingsAndTheAddedHelpersOfTheRejectedEdit()
    {
        var rejected = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderService.Unused",
            ["declaration"] = "public int Unused() => Helper() + ImmutableArray<int>.Empty.Length + Absent();",
            ["add"] = new[] { "private static int Helper() => 7;" },
            ["usings"] = new[] { "System.Collections.Immutable" },
        });

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);

        var token = Token(rejected);
        var replayed = await server.CallAsync("replace_symbol", new()
        {
            ["retryWith"] = token,
            ["allowErrors"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("dryRun", replayed, StringComparison.Ordinal);
        Assert.Contains("using System.Collections.Immutable;", replayed, StringComparison.Ordinal);
        Assert.Contains("private static int Helper() => 7;", replayed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryWith_AgainstTheWrongEditToolNamesTheOneThatHoldsIt()
    {
        var rejected = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderService.Unused",
            ["declaration"] = "public int Unused() => Absent();",
        });

        Assert.StartsWith("ERROR CompileRegression", rejected, StringComparison.Ordinal);

        var wrong = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = Token(rejected) });

        Assert.StartsWith("ERROR InvalidArgument", wrong, StringComparison.Ordinal);
        Assert.Contains("was issued by replace_symbol", wrong, StringComparison.Ordinal);
    }

    private static string Token(string rejection)
    {
        var marker = rejection.IndexOf("retryWith=", StringComparison.Ordinal);

        Assert.True(marker >= 0, rejection);

        var tail = rejection.AsSpan(marker + "retryWith=".Length);
        var end = tail.IndexOfAny(" \r\n");

        return new string(end < 0 ? tail : tail[..end]);
    }

    [Fact]
    public async Task AMalformedDeclaration_QuotesTheTextAroundTheFirstParseError()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderService.Unused",
            ["declaration"] = "public int Unused() => 7 + ;",
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("did not parse", text, StringComparison.Ordinal);
        Assert.Contains("at offset ", text, StringComparison.Ordinal);
        Assert.Contains("public int Unused() => 7 + ;", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMalformedEntryOfDeclarations_NamesWhichEntryItCameFrom()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderService.Unused", "OrderService.NeverCalled" },
            ["declarations"] = new[] { "public int Unused() => 7;", "private int NeverCalled( => 42;" },
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("declarations[1]", text, StringComparison.Ordinal);
        Assert.Contains("at offset ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ByAQualifiedNameNamingTheWrongNamespace_DoesNotAnswerAnotherType()
    {
        var wrong = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "System.Collections.StringBuilder" });
        var right = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "System.Text.StringBuilder" });

        Assert.StartsWith("ERROR", wrong, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", right, StringComparison.Ordinal);
        Assert.Contains("T:System.Text.StringBuilder", right, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_FromMetadata_ReportsWhatItTruncated()
    {
        var all = await server.CallAsync("search_symbols", new() { ["query"] = "Timer" });
        var one = await server.CallAsync("search_symbols", new() { ["query"] = "Timer", ["maxResults"] = 1 });

        Assert.Contains("from referenced assemblies", all, StringComparison.Ordinal);
        Assert.Contains("truncated", one, StringComparison.Ordinal);
        Assert.StartsWith("1/", one, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMutatingTool_GivenANameOnlyMetadataMatches_AnswersOnTheNameItWasGiven()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "StringBuilder",
            ["body"] = "=> 1;",
            ["dryRun"] = true,
        });

        Assert.StartsWith("ERROR SymbolNotFound", text, StringComparison.Ordinal);
        Assert.Contains("'StringBuilder' did not resolve", text, StringComparison.Ordinal);
        Assert.DoesNotContain("T:System.Text.StringBuilder", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunTests_WithAParallelOutsideTheAcceptedRange_IsRejectedWithARemedy()
    {
        var text = await server.CallAsync("run_tests", new() { ["parallel"] = 99 });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("outside the accepted range 0-10", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    private static Task<TerseServerProcess> StartedAsync(string fixture)
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", fixture);

        return TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, fixture + ".slnx")],
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FindFiles_WithAnAbsoluteRoot_ListsThatDirectoryAndSaysItIsOutsideTheWorkspace()
    {
        var outside = Path.GetDirectoryName(TerseServerFixture.FixtureRoot)!;
        var text = await server.CallAsync("find_files", new()
        {
            ["glob"] = "**/*.slnx",
            ["root"] = outside,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("outside-workspace", text, StringComparison.Ordinal);
        Assert.Contains("FixtureSolution.slnx", text, StringComparison.Ordinal);
        Assert.Contains(outside.Replace('\\', '/'), text.Replace("\\\\", "/", StringComparison.Ordinal).Replace('\\', '/'), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithARootThatDoesNotExist_SaysSoInsteadOfAnsweringZero()
    {
        var text = await server.CallAsync("find_files", new()
        {
            ["glob"] = "*",
            ["root"] = Path.Combine(Path.GetTempPath(), "terse-no-such-directory-4b7c"),
        });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithRootAndTracked_IsRefusedRatherThanListingWithoutTheFilter()
    {
        var text = await server.CallAsync("find_files", new()
        {
            ["glob"] = "*",
            ["root"] = Path.GetTempPath(),
            ["tracked"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithABatchMixingACSharpFileAndAMarkdownFile_IsAcceptedUnderTheOneForce()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["force"] = true,
            ["dryRun"] = true,
            ["files"] = new object[]
            {
                new Dictionary<string, object?> { ["path"] = "probe-mixed.md", ["content"] = "probe\n" },
                new Dictionary<string, object?>
                {
                    ["path"] = "src/Fixture.Trading/ProbeMixed.cs",
                    ["content"] = "namespace Fixture.Trading;\n\npublic static class ProbeMixed\n{\n    public static int Answer() => 7;\n}\n",
                },
            },
        });

        Assert.False(text.Contains("ERROR", StringComparison.Ordinal), "write_text answered an error, in full: " + text);
        Assert.Contains("probe-mixed.md", text, StringComparison.Ordinal);
        Assert.Contains("ProbeMixed.cs", text, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(TerseServerFixture.FixtureRoot, "probe-mixed.md")));
    }

    [Fact]
    public async Task WriteText_WithForceAndAnAbsolutePathOutsideEveryRoot_WritesItAndSaysSo()
    {
        var probe = Path.Combine(Path.GetTempPath(), "terse-outside-probe-i310.cs");

        try
        {
            var refused = await server.CallAsync("write_text", new()
            {
                ["path"] = probe,
                ["content"] = "public static class OutsideProbe;\n",
            });

            Assert.Contains("ERROR OutOfWorkspace", refused, StringComparison.Ordinal);
            Assert.Contains("force=true", refused, StringComparison.Ordinal);

            var written = await server.CallAsync("write_text", new()
            {
                ["path"] = probe,
                ["content"] = "public static class OutsideProbe;\n",
                ["force"] = true,
            });

            Assert.DoesNotContain("ERROR", written, StringComparison.Ordinal);
            Assert.Contains("outside-workspace", written, StringComparison.Ordinal);
            Assert.True(File.Exists(probe));
            Assert.Equal("public static class OutsideProbe;\n", (await File.ReadAllTextAsync(probe, TestContext.Current.CancellationToken)).Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(probe);
        }
    }

    [Fact]
    public async Task Analyze_WithPaths_CoversEveryNamedFileInOnePass()
    {
        const string First = "src/Fixture.Trading/OrderService.cs";
        const string Second = "src/Fixture.Trading/Awkward.cs";

        var one = await server.CallAsync("analyze", new() { ["path"] = First });
        var two = await server.CallAsync("analyze", new() { ["path"] = Second });
        var both = await server.CallAsync("analyze", new() { ["paths"] = new[] { First, Second } });

        Assert.Contains("OrderService.cs", one, StringComparison.Ordinal);
        Assert.Contains("Awkward.cs", two, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", both, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", both, StringComparison.Ordinal);
        Assert.Contains("Awkward.cs", both, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithAPathsEntryCarryingAComma_IsRefusedRatherThanMisScoped()
    {
        var text = await server.CallAsync("analyze", new() { ["paths"] = new[] { "src/Fixture.Trading/OrderService.cs,src/Fixture.Trading/Awkward.cs" } });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangedFiles_WithATrackedModification_EndsWithTheDiffSymbolsCallForIt()
    {
        try
        {
            await server.CallAsync("edit_text", new()
            {
                ["path"] = "notes.md",
                ["oldText"] = "# Fixture notes",
                ["newText"] = "# Fixture notes, momentarily changed",
            });

            var text = await server.CallAsync("changed_files", new() { ["path"] = "notes.md" });

            Assert.Contains("notes.md", text, StringComparison.Ordinal);
            Assert.Contains("next: diff_symbols path=\"notes.md\"", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["ref"] = "HEAD" });
        }
    }

    [Fact]
    public async Task ChangedFiles_WithStaged_AnswersTheIndexRatherThanTheWorkingTree()
    {
        try
        {
            await server.CallAsync("write_text", new() { ["path"] = "terse-staged-probe.txt", ["content"] = "probe\n" });
            await server.CallAsync("edit_text", new()
            {
                ["path"] = "notes.md",
                ["oldText"] = "# Fixture notes",
                ["newText"] = "# Fixture notes, momentarily changed",
            });

            var working = await server.CallAsync("changed_files", []);
            var staged = await server.CallAsync("changed_files", new() { ["staged"] = true });

            Assert.Contains("notes.md", working, StringComparison.Ordinal);
            Assert.Contains("terse-staged-probe.txt", working, StringComparison.Ordinal);

            Assert.DoesNotContain("ERROR", staged, StringComparison.Ordinal);
            Assert.DoesNotContain("notes.md", staged, StringComparison.Ordinal);
            Assert.DoesNotContain("terse-staged-probe.txt", staged, StringComparison.Ordinal);
            Assert.DoesNotContain("next: diff_symbols", staged, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "terse-staged-probe.txt", ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["ref"] = "HEAD" });
        }
    }

    [Fact]
    public async Task ChangedFiles_WithUntrackedFalse_DropsTheFilesGitDoesNotTrack()
    {
        try
        {
            await server.CallAsync("write_text", new() { ["path"] = "terse-untracked-probe.txt", ["content"] = "probe\n" });

            var all = await server.CallAsync("changed_files", []);
            var tracked = await server.CallAsync("changed_files", new() { ["untracked"] = false });

            Assert.Contains("terse-untracked-probe.txt", all, StringComparison.Ordinal);
            Assert.DoesNotContain("terse-untracked-probe.txt", tracked, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "terse-untracked-probe.txt", ["delete"] = true });
        }
    }

    [Fact]
    public async Task ReadText_OnAWholeMarkdownFile_NamesTheSectionsThatAddressItInsteadOfAnAnchor()
    {
        var whole = await server.CallAsync("read_text", new() { ["path"] = "notes.md" });
        var ranged = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["startLine"] = 1, ["endLine"] = 5 });

        Assert.Contains("sections=3", whole, StringComparison.Ordinal);
        Assert.Contains("## Open", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("sections=", ranged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkspaceStatus_Verbose_ReportsHowMuchMemoryTheLiveServersHold()
    {
        var verbose = await server.CallAsync("workspace_status", new() { ["verbose"] = true });
        var quiet = await server.CallAsync("workspace_status", []);

        Assert.Contains("live terse server(s) holding", verbose, StringComparison.Ordinal);
        Assert.DoesNotContain("this server 0MB", verbose, StringComparison.Ordinal);
        Assert.DoesNotContain("holding 0MB", verbose, StringComparison.Ordinal);
        Assert.DoesNotContain("live terse server(s) holding", quiet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WhenTheTypeAlreadyDeclaresThatSignature_IsRefusedBeforeAnythingIsCompiled()
    {
        var taken = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "OrderService",
            ["declaration"] = "public int Unused() => 7;",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR NameTaken", taken, StringComparison.Ordinal);
        Assert.Contains("Unused()", taken, StringComparison.Ordinal);
        Assert.Contains("remedy:", taken, StringComparison.Ordinal);
        Assert.DoesNotContain("CompileRegression", taken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAnOverloadNoExistingMemberDeclares_StillLands()
    {
        var overloaded = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "OrderService",
            ["declaration"] = "public bool Submit(Order order, decimal limit) => Submit(order);",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", overloaded, StringComparison.Ordinal);
        Assert.Contains("dryRun", overloaded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithPathsNamingADirectory_CoversEveryFileUnderIt()
    {
        const string Directory = "src/Fixture.Trading";
        const string Elsewhere = "src/Fixture.Trading/Views/OrderViewModel.cs";

        var elsewhereOnly = await server.CallAsync("analyze", new() { ["path"] = Elsewhere });
        var both = await server.CallAsync("analyze", new() { ["paths"] = new[] { Elsewhere, Directory } });

        Assert.DoesNotContain("ERROR", elsewhereOnly, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.cs", elsewhereOnly, StringComparison.Ordinal);

        Assert.DoesNotContain("ERROR", both, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", both, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WhenABatchedIdNearlyMatches_NamesTheNearestIdsTheSingularPathWouldHave()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Ad", "OrderBook.Add" },
        });

        var line = Array.Find(
            text.Split('\n'),
            candidate => candidate.StartsWith("NOT_RESOLVED OrderBook.Ad ", StringComparison.Ordinal));

        Assert.NotNull(line);
        Assert.Contains("declares no such member", line, StringComparison.Ordinal);
        Assert.Contains("OrderBook.Add(Order)", line, StringComparison.Ordinal);
        Assert.Contains("public void Add(Order order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WhenABatchedIdHasNoNearestName_KeepsTheGenericRemedyOutOfTheAnswer()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Add", "Fixture.Trading.NoSuchMember" },
        });

        var line = Array.Find(
            text.Split('\n'),
            candidate => candidate.StartsWith("NOT_RESOLVED Fixture.Trading.NoSuchMember", StringComparison.Ordinal));

        Assert.Equal(
            "NOT_RESOLVED Fixture.Trading.NoSuchMember  did not resolve",
            line?.TrimEnd('\r'));
    }

    [Fact]
    public async Task SearchSymbols_WithSectionPathAnswersOnlyTheDeclarationsThatFileHolds()
    {
        var everywhere = await server.CallAsync("search_symbols", new() { ["query"] = "Add" });
        var inFile = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "Add",
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
        });

        Assert.Contains("ServiceBag.AddScoped", everywhere, StringComparison.Ordinal);
        Assert.StartsWith("1 symbols", inFile, StringComparison.Ordinal);
        Assert.Contains("M:Fixture.Trading.OrderBook.Add(Fixture.Trading.Order)", inFile, StringComparison.Ordinal);
        Assert.DoesNotContain("ServiceBag.AddScoped", inFile, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTE path=", inFile, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithAPathThatDeclaresNoMatch_FallsBackToTheWholeSolution()
    {
        var text = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "Add",
            ["path"] = "src/Fixture.Trading/OrderSide.cs",
        });

        Assert.Contains("M:Fixture.Trading.OrderBook.Add(Fixture.Trading.Order)", text, StringComparison.Ordinal);
        Assert.Contains("ServiceBag.AddScoped", text, StringComparison.Ordinal);
        Assert.Contains("NOTE path= declared no match - the whole solution was searched", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithQueriesAndAPathThatDeclaresOnlySomeOfThem_SaysWhichQueryFellBack()
    {
        var text = await server.CallAsync("search_symbols", new()
        {
            ["queries"] = new[] { "OrderSide", "Add" },
            ["path"] = "src/Fixture.Trading/OrderSide.cs",
        });

        Assert.Contains("ServiceBag.AddScoped", text, StringComparison.Ordinal);
        Assert.Contains("NOTE q2 'Add': path= declared no match - the whole solution was searched", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTE q1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithAPathNamingNoDocument_AnswersDocumentNotFound()
    {
        var text = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "Add",
            ["path"] = "src/Fixture.Trading/NoSuchFile.cs",
        });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
        Assert.Contains("src/Fixture.Trading/NoSuchFile.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithRename_AppliesADeclarationWhoseNameDiffersFromItsSymbolId()
    {
        const string Renamed = "public void Append(Order order)\n{\n    if (!bySymbol.TryGetValue(order.Symbol, out var orders))\n    {\n        orders = [];\n        bySymbol[order.Symbol] = orders;\n    }\n\n    orders.Add(order);\n}";

        var refused = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Add" },
            ["declarations"] = new[] { Renamed },
            ["dryRun"] = true,
        });

        var applied = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderBook.Add" },
            ["declarations"] = new[] { Renamed },
            ["rename"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", refused, StringComparison.Ordinal);
        Assert.Contains("pass rename=true", refused, StringComparison.Ordinal);
        Assert.Contains("rename_symbol", refused, StringComparison.Ordinal);
        Assert.Contains("dryRun", applied, StringComparison.Ordinal);
        Assert.Contains("-    public void Add(Order order)", applied, StringComparison.Ordinal);
        Assert.Contains("+    public void Append(Order order)", applied, StringComparison.Ordinal);
        Assert.Contains("NOTE renamed: Add -> Append", applied, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithTokens_AnswersTheWholeFilesBudgetCountWhateverRangeWasRead()
    {
        var characters = (await File.ReadAllTextAsync(
            Path.Combine(TerseServerFixture.FixtureRoot, "appsettings.json"),
            TestContext.Current.CancellationToken)).Length;

        var whole = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["tokens"] = true });
        var ranged = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["tokens"] = true,
            ["startLine"] = 1,
            ["endLine"] = 1,
        });

        var plain = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json" });
        var stamp = string.Create(CultureInfo.InvariantCulture, $"tokens={(characters + 3) / 4}");

        Assert.Equal(stamp, TokenStamp(whole));
        Assert.Equal(stamp, TokenStamp(ranged));
        Assert.DoesNotContain("tokens=", plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithTokensOnACsFile_StampsTheOutlineItAnswersInstead()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["tokens"] = true,
        });

        var characters = (await File.ReadAllTextAsync(
            Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderBook.cs"),
            TestContext.Current.CancellationToken)).Length;

        Assert.Contains("OrderBook.Add", text, StringComparison.Ordinal);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"tokens={(characters + 3) / 4}"), TokenStamp(text));
    }

    private static string TokenStamp(string text) => text
        .Split('\n')
        .Select(line => line.TrimEnd('\r'))
        .Single(line => line.StartsWith("tokens=", StringComparison.Ordinal));

    [Fact]
    public async Task ReadText_WithTokensAtARef_StampsTheHistoricalTextItReturned()
    {
        var ranged = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["ref"] = "HEAD",
            ["tokens"] = true,
        });

        var outlined = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["ref"] = "HEAD",
            ["tokens"] = true,
        });

        Assert.Contains("MaxVolume", ranged, StringComparison.Ordinal);
        Assert.StartsWith("tokens=", TokenStamp(ranged), StringComparison.Ordinal);
        Assert.NotEqual("tokens=0", TokenStamp(ranged));
        var counted = int.Parse(TokenStamp(outlined)["tokens=".Length..], CultureInfo.InvariantCulture);

        Assert.Contains("OrderBook.Add", outlined, StringComparison.Ordinal);
        Assert.NotEqual("tokens=0", TokenStamp(outlined));
        Assert.True(counted * 4 > outlined.Length, string.Create(CultureInfo.InvariantCulture, $"tokens={counted} counts the outline, not the file it outlines\n{outlined}"));
    }

    [Fact]
    public async Task GetSymbolSource_WithOneUnresolvableIdInSymbolIds_KeepsTheBatchContract()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "Fixture.Trading.NoSuchMemberAtAll" },
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED Fixture.Trading.NoSuchMemberAtAll", text, StringComparison.Ordinal);
        Assert.Contains("1 symbols", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithARefAndBytes_AnswersTheBlobSizeAtThatRef()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "notes.md",
            ["ref"] = "HEAD",
            ["bytes"] = true,
        });

        var marker = text.LastIndexOf("bytes=", StringComparison.Ordinal);

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("bytes=UNRESOLVED", text, StringComparison.Ordinal);
        Assert.True(marker >= 0, text);

        var tail = text.AsSpan(marker + "bytes=".Length);
        var end = tail.IndexOfAny(" \r\n");
        var digits = end < 0 ? tail : tail[..end];

        Assert.True(long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size) && size > 0, text);
    }

    [Fact]
    public async Task DiffTextAndDiffSymbols_WithStaged_AnswerTheIndexRatherThanTheWorkingTree()
    {
        try
        {
            await server.CallAsync("edit_text", new()
            {
                ["path"] = "notes.md",
                ["oldText"] = "# Fixture notes",
                ["newText"] = "# Fixture notes, momentarily changed",
            });

            var working = await server.CallAsync("diff_text", new() { ["path"] = "notes.md" });
            var staged = await server.CallAsync("diff_text", new() { ["path"] = "notes.md", ["staged"] = true });
            var mapped = await server.CallAsync("diff_symbols", new() { ["path"] = "notes.md", ["staged"] = true });

            Assert.Contains("momentarily changed", working, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", staged, StringComparison.Ordinal);
            Assert.DoesNotContain("momentarily changed", staged, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", mapped, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "notes.md", ["ref"] = "HEAD" });
        }
    }

    [Fact]
    public async Task History_WithDescribe_AnswersHeadsPositionAgainstTheNearestTag()
    {
        var text = await server.CallAsync("history", new() { ["describe"] = true });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("tag=", text, StringComparison.Ordinal);
        Assert.Contains("sha=", text, StringComparison.Ordinal);
        Assert.Contains("dirty=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_WithDescribeAndAFilter_IsRefusedNamingWhatItCannotCombine()
    {
        var text = await server.CallAsync("history", new() { ["describe"] = true, ["tags"] = true });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("tags=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AListing_WithAMaxResultsTheCallerPassed_StillCountsTheCapButNeverAdvisesRaisingIt()
    {
        var capped = await server.CallAsync("search_text", new()
        {
            ["query"] = "Order",
            ["glob"] = "**/*.cs",
            ["maxResults"] = 2,
        });

        var tags = await server.CallAsync("history", new() { ["tags"] = true, ["maxResults"] = 2 });

        Assert.Contains("truncated", capped, StringComparison.Ordinal);
        Assert.Contains("narrow with glob=", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("maxResults=", capped, StringComparison.Ordinal);
        Assert.Contains("more tags exist than were listed", tags, StringComparison.Ordinal);
        Assert.DoesNotContain("raise maxResults=", tags, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Build_CalledTwiceWithIdenticalArguments_ReplaysTheVerdictAsUnchanged()
    {
        var arguments = new Dictionary<string, object?>
        {
            ["project"] = "Fixture.Trading",
            ["properties"] = new[] { "TerseBacklogProbe=1" },
        };

        var second = await server.CallAsync("build", [with(arguments)]);

        for (var attempt = 0; attempt < 30; attempt++)
        {
            second = await server.CallAsync("build", [with(arguments)]);

            if (second.StartsWith("build UNCHANGED", StringComparison.Ordinal))
                break;

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.StartsWith("build UNCHANGED", second, StringComparison.Ordinal);
        Assert.Contains("nothing was written since this exact call", second, StringComparison.Ordinal);
        Assert.Contains("previous: build ok", second, StringComparison.Ordinal);
        Assert.Contains("force=true re-runs it", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAFieldWithAnInitializer_ReturnsADeclarationReplaceSymbolAccepts()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderBook.bySymbol" });
        var body = source
            .Split('\n')
            .SkipWhile(line => !line.StartsWith("private", StringComparison.Ordinal))
            .TakeWhile(line => !line.StartsWith("compilations=", StringComparison.Ordinal))
            .ToArray();

        var declaration = string.Join('\n', body).TrimEnd('\n');

        var diff = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderBook.bySymbol",
            ["declaration"] = declaration,
            ["dryRun"] = true,
        });

        Assert.StartsWith("private readonly Dictionary<string, List<Order>> bySymbol =", declaration, StringComparison.Ordinal);
        Assert.EndsWith(";", declaration, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", diff, StringComparison.Ordinal);
        Assert.Contains("0 files changed", diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithGlobs_AnswersEveryGlobUnderItsOwnHeaderInOneCall()
    {
        var text = await server.CallAsync("find_files", new()
        {
            ["globs"] = new[] { "**/OrderBook.cs", "**/*.csproj", "**/nothing-matches-this.zzz" },
        });

        Assert.StartsWith("3 globs", text, StringComparison.Ordinal);
        Assert.Contains("**/OrderBook.cs", text, StringComparison.Ordinal);
        Assert.Contains("**/*.csproj", text, StringComparison.Ordinal);
        Assert.Contains("**/nothing-matches-this.zzz", text, StringComparison.Ordinal);
        Assert.Contains("OrderBook.cs", text, StringComparison.Ordinal);
        Assert.Contains("1 files", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithSymbolIds_OutlinesEveryTypeInOneCallAndReportsAnUnresolvedIdInline()
    {
        var text = await server.CallAsync("get_type_outline", new()
        {
            ["symbolIds"] = new[] { "OrderBook", "OrderService", "NoSuchTypeHere" },
        });

        Assert.StartsWith("2/3 types", text, StringComparison.Ordinal);
        Assert.Contains("OrderBook.Add", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.Submit", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED NoSuchTypeHere", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_ForAWholeLargeMarkdownFile_AnswersTheSectionMapAndASteerInsteadOfTheText()
    {
        const string Probe = "terse-markdown-map-probe.md";
        var filler = string.Join('\n', Enumerable.Repeat("body text that is long enough to pass the map threshold for a markdown read", 200));
        var content = "# Probe\n\n## First\n\n" + filler + "\n\nUNIQUE-BODY-MARKER\n\n## Second\n\nlast line\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content });

        try
        {
            var mapped = await server.CallAsync("read_text", new() { ["path"] = Probe });

            Assert.Contains("## First", mapped, StringComparison.Ordinal);
            Assert.Contains("## Second", mapped, StringComparison.Ordinal);
            Assert.Contains("the section map replaced", mapped, StringComparison.Ordinal);
            Assert.DoesNotContain("UNIQUE-BODY-MARKER", mapped, StringComparison.Ordinal);

            var whole = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("UNIQUE-BODY-MARKER", whole, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task FindFiles_WithGlobsAndRoot_AnswersEveryGlobUnderItsOwnHeaderOverThatDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("terse-root-globs-");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "alpha.cs"), "class A;", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "beta.md"), "# b", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("find_files", new()
            {
                ["globs"] = new[] { "**/*.cs", "**/*.md", "**/*.zzz" },
                ["root"] = directory.FullName,
            });

            Assert.StartsWith("3 globs", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("outside-workspace", text, StringComparison.Ordinal);
            Assert.Contains("**/*.zzz", text, StringComparison.Ordinal);
            Assert.True(text.IndexOf("alpha.cs", StringComparison.Ordinal) < text.IndexOf("**/*.md", StringComparison.Ordinal), text);
            Assert.True(text.IndexOf("beta.md", StringComparison.Ordinal) > text.IndexOf("**/*.md", StringComparison.Ordinal), text);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task FindFiles_WithGlobsAndARelativeRoot_RefusesTheRootOnceForTheWholeBatch()
    {
        var text = await server.CallAsync("find_files", new()
        {
            ["globs"] = new[] { "*.cs", "*.md" },
            ["root"] = "relative/dir",
        });

        Assert.Contains("is not an absolute path", text, StringComparison.Ordinal);
        Assert.DoesNotContain("'globs' was passed with 'root'", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithSymbolIdInsteadOfTypeSymbolId_ResolvesTheSameContainer()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["symbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public int AliasProbeCount() => 0;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("AliasProbeCount", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetDiagnostics_WithTheSeverityAlias_AcceptsItAndAnswersAsMinSeverityDoes()
    {
        await server.CallAsync("get_diagnostics", new() { ["minSeverity"] = "error" });

        var aliased = await server.CallAsync("get_diagnostics", new() { ["severity"] = "error" });
        var canonical = await server.CallAsync("get_diagnostics", new() { ["minSeverity"] = "error" });

        Assert.DoesNotContain("unrecognized severity", aliased, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR InvalidArgument", aliased, StringComparison.Ordinal);
        Assert.Equal(WithoutTheReplayNote(canonical), WithoutTheReplayNote(aliased));
    }

    private static string WithoutTheReplayNote(string text) => string.Join(
        '\n',
        text.Split('\n').Where(line => !line.Contains("UNCHANGED - nothing was written", StringComparison.Ordinal)));

    [Fact]
    public async Task ATool_RefusingAnUnrecognizedParameter_NamesTheRunningVersionSoSkillDriftIsLegible()
    {
        var unrecognized = await server.CallAsync("find_files", new() { ["mask"] = "**/*.cs" });
        var missing = await server.CallAsync("get_symbol", []);

        Assert.Contains("unrecognized mask", unrecognized, StringComparison.Ordinal);
        Assert.Contains("running terse=", unrecognized, StringComparison.Ordinal);
        Assert.Contains("version drift", unrecognized, StringComparison.Ordinal);
        Assert.DoesNotContain("running terse=", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WhenTheListingIsWide_EndsWithTheDepthThatWouldFoldIt()
    {
        var listing = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["maxResults"] = 200 });
        var folded = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["depth"] = 1, ["maxResults"] = 200 });

        Assert.Contains("next: depth=1 folds this to 2 rows", listing, StringComparison.Ordinal);
        Assert.Contains("src/**", folded, StringComparison.Ordinal);
        Assert.Contains("x28 files", folded, StringComparison.Ordinal);
        Assert.DoesNotContain("next: depth=", folded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditIntroducingAnInfoDiagnostic_CountsItInsteadOfAnsweringAsIfTheTierDidNotExist()
    {
        const string Probe = "src/Fixture.Trading/TerseInfoProbe.cs";
        const string Unused = "namespace Fixture.Trading;\n\npublic sealed class TerseInfoProbe\n{\n    public int Probe()\n    {\n        var unused = 1;\n\n        return 2;\n    }\n}\n";

        Dictionary<string, object?> delete = new() { ["path"] = Probe, ["delete"] = true, ["force"] = true };

        var written = await RetriedPastTheBuildHostAsync(new() { ["path"] = Probe, ["force"] = true, ["content"] = Unused }, delete);

        try
        {
            Assert.Contains("info=1 introduced", written, StringComparison.Ordinal);
            Assert.Contains("compiler tier only", written, StringComparison.Ordinal);
            Assert.Contains("analyze changed=true severity=info", written, StringComparison.Ordinal);
            Assert.DoesNotContain("CS0219", written, StringComparison.Ordinal);

            var verbose = await RetriedPastTheBuildHostAsync(
                new()
                {
                    ["path"] = Probe,
                    ["force"] = true,
                    ["verbose"] = true,
                    ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseInfoProbe\n{\n    public int Probe()\n    {\n        var spare = 1;\n\n        return 2;\n    }\n}\n",
                },
                new() { ["path"] = Probe, ["force"] = true, ["content"] = Unused });

            Assert.Contains("CS0219", verbose, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", delete);
        }
    }

    [Fact]
    public async Task RenameSymbol_WithTheOldNameLeftInACommentOrString_ReportsThemAsNotRewritten()
    {
        const string Probe = "src/Fixture.Trading/RenameEcho.cs";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["force"] = true,
            ["content"] = "namespace Fixture.Trading;\n\n// RenameEcho is named here on purpose.\npublic sealed class RenameEcho\n{\n    public string Label => \"RenameEcho lives here\";\n}\n",
        });

        try
        {
            var renamed = await server.CallAsync("rename_symbol", new()
            {
                ["symbolId"] = "T:Fixture.Trading.RenameEcho",
                ["newName"] = "RenameSignal",
                ["dryRun"] = true,
            });

            Assert.Contains("NOT rewritten, a match inside a comment is not decidable", renamed, StringComparison.Ordinal);
            Assert.Contains("NOT rewritten, a match inside a string is not decidable", renamed, StringComparison.Ordinal);
            Assert.Contains("  HEURISTIC comment  ", renamed, StringComparison.Ordinal);
            Assert.Contains("RenameEcho.cs:3", renamed, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC", renamed, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task AnalyzeFormatCleanup_Unscoped_EndBySteeringToGate()
    {
        var analyze = await server.CallAsync("analyze", new() { ["maxResults"] = 3, ["includeDeadCode"] = false });
        var format = await server.CallAsync("format", new() { ["verify"] = true });
        var cleanup = await server.CallAsync("cleanup", new() { ["verify"] = true, ["fix"] = "style" });
        var scoped = await server.CallAsync("format", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["verify"] = true });

        Assert.Contains("next: gate - the unscoped end-of-task sweep", analyze, StringComparison.Ordinal);
        Assert.Contains("next: gate dryRun=true", format, StringComparison.Ordinal);
        Assert.Contains("next: gate dryRun=true", cleanup, StringComparison.Ordinal);
        Assert.DoesNotContain("next: gate", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkspaceStatus_WithGuard_JudgesAShellCommandWithoutRunningIt()
    {
        var denied = await server.CallAsync("workspace_status", new() { ["guard"] = "grep -rn Submit src/Fixture.Trading/OrderService.cs" });
        var allowed = await server.CallAsync("workspace_status", new() { ["guard"] = "git commit -m \"probe\"" });

        Assert.Contains("guard DENIED", denied, StringComparison.Ordinal);
        Assert.Contains("search_text query=\"Submit\" glob=\"src/Fixture.Trading/OrderService.cs\"", denied, StringComparison.Ordinal);
        Assert.DoesNotContain("documents=", denied, StringComparison.Ordinal);
        Assert.Contains("guard ALLOWED", allowed, StringComparison.Ordinal);
        Assert.DoesNotContain("documents=", allowed, StringComparison.Ordinal);
    }

    private async Task<string> RetriedPastTheBuildHostAsync(Dictionary<string, object?> arguments, Dictionary<string, object?> restore)
    {
        var text = await server.CallAsync("write_text", arguments);

        if (!text.StartsWith("ERROR Transient", StringComparison.Ordinal))
            return text;

        await server.CallAsync("write_text", restore);

        return await server.CallAsync("write_text", arguments);
    }

    [Fact]
    public async Task ARunOfWriteTextDeletesOrRestores_DrawsNoFilesSteerItCannotExpress()
    {
        const string First = "terse-steer-delete-probe-one.txt";
        const string Second = "terse-steer-delete-probe-two.txt";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new object[]
            {
            new Dictionary<string, object> { ["path"] = First, ["content"] = "one\n" },
            new Dictionary<string, object> { ["path"] = Second, ["content"] = "two\n" },
            },
        });

        var firstDelete = await server.CallRawAsync("write_text", new() { ["path"] = First, ["delete"] = true });
        var secondDelete = await server.CallRawAsync("write_text", new() { ["path"] = Second, ["delete"] = true });
        var firstRestore = await server.CallRawAsync("write_text", new() { ["path"] = "notes.md", ["ref"] = "HEAD" });
        var secondRestore = await server.CallRawAsync("write_text", new() { ["path"] = "appsettings.json", ["ref"] = "HEAD" });

        Assert.DoesNotContain("ERROR", firstDelete, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", secondDelete, StringComparison.Ordinal);
        Assert.DoesNotContain("calls in a row", secondDelete, StringComparison.Ordinal);
        Assert.DoesNotContain("calls in a row", firstRestore, StringComparison.Ordinal);
        Assert.DoesNotContain("calls in a row", secondRestore, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASteerAppendedAfterAPayload_StartsOnItsOwnLineWhenTheClientConcatenatesTheBlocks()
    {
        await server.CallAsync("workspace_status", []);
        await server.CallRawAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs" });

        var second = await server.Client.CallToolAsync(
            "get_file_outline",
            new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/Order.cs" },
            cancellationToken: TestContext.Current.CancellationToken);
        var blocks = second.Content.OfType<TextContentBlock>().Select(block => block.Text).ToArray();
        var concatenated = string.Concat(blocks);

        Assert.Single(blocks);
        Assert.Contains("\n2 get_file_outline calls in a row - these are ONE call: paths=", concatenated, StringComparison.Ordinal);
        Assert.DoesNotContain("\n\n2 get_file_outline", concatenated, StringComparison.Ordinal);
        Assert.All(
            concatenated.Split('\n').Where(line => line.Contains("calls in a row", StringComparison.Ordinal)),
            line => Assert.StartsWith("2 get_file_outline calls in a row", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoCallsThatDifferInACallWideArgument_DrawNoSteerClaimingTheyAreOneCall()
    {
        await server.CallAsync("workspace_status", []);
        await server.CallRawAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["verbose"] = true });

        var second = await server.CallRawAsync("read_text", new() { ["path"] = "src/Fixture.Trading/Order.cs" });

        Assert.DoesNotContain("calls in a row", second, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderSide.cs", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithForceAndAnAbsolutePathOutsideEveryRoot_EditsItAndSaysSo()
    {
        var probe = Path.Combine(Path.GetTempPath(), "terse-outside-probe-i688.cs");
        await File.WriteAllTextAsync(probe, "public static class OutsideProbe\n{\n    public static int Answer() => 1;\n}\n", TestContext.Current.CancellationToken);

        try
        {
            var refused = await server.CallAsync("edit_text", new() { ["path"] = probe, ["oldText"] = "=> 1;", ["newText"] = "=> 2;" });

            Assert.Contains("ERROR OutOfWorkspace", refused, StringComparison.Ordinal);
            Assert.Contains("force=true", refused, StringComparison.Ordinal);

            var edited = await server.CallAsync("edit_text", new() { ["path"] = probe, ["oldText"] = "=> 1;", ["newText"] = "=> 2;", ["force"] = true });

            Assert.DoesNotContain("ERROR", edited, StringComparison.Ordinal);
            Assert.Contains("outside-workspace", edited, StringComparison.Ordinal);
            Assert.Contains("=> 2;", await File.ReadAllTextAsync(probe, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var climbed = await server.CallAsync("edit_text", new() { ["path"] = "../terse-outside-relative-i688.md", ["oldText"] = "a", ["newText"] = "b", ["force"] = true });

            Assert.Contains("ERROR OutOfWorkspace", climbed, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(probe);
        }
    }

    private static async Task<string> PackedArchiveAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), "terse-archive-" + Path.GetRandomFileName() + ".nupkg");
        var cancellation = TestContext.Current.CancellationToken;

        await using (var archive = await System.IO.Compression.ZipFile.OpenAsync(path, System.IO.Compression.ZipArchiveMode.Create, cancellation))
        {
            archive.CreateEntry("tools/");
            await EntryWrittenAsync(archive, "terse.nuspec", "<package><id>terse</id></package>"u8.ToArray());
            await EntryWrittenAsync(archive, "tools/net10.0/any/DotnetToolSettings.xml", "<DotNetCliTool Version=\"2\"><Commands><Command Name=\"terse\" EntryPoint=\"terse.dll\" Runner=\"dotnet\" /></Commands></DotNetCliTool>"u8.ToArray());
            await EntryWrittenAsync(archive, "tools/net10.0/any/terse.dll", [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00]);
        }

        return path;
    }

    private static async Task EntryWrittenAsync(System.IO.Compression.ZipArchive archive, string name, byte[] content)
    {
        await using var stream = await archive.CreateEntry(name).OpenAsync(TestContext.Current.CancellationToken);
        await stream.WriteAsync(content, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task FindFiles_WithAnArchiveRoot_ListsItsFileEntriesWithTheirSizes()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("find_files", new() { ["root"] = archive, ["stamps"] = true });

            Assert.StartsWith("3 entries", text, StringComparison.Ordinal);
            Assert.Matches(@"terse\.nuspec  \d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ  33", text);
            Assert.Contains("tools/net10.0/any/DotnetToolSettings.xml", text, StringComparison.Ordinal);
            Assert.Matches(@"tools/net10\.0/any/terse\.dll  \S+  10", text);
            Assert.Contains("archive  " + Path.GetFullPath(archive), text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task FindFiles_WithAnArchiveRootAndAGlob_KeepsOnlyTheMatchingEntries()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("find_files", new() { ["root"] = archive, ["glob"] = "**/*.xml" });

            Assert.Contains("tools/net10.0/any/DotnetToolSettings.xml", text, StringComparison.Ordinal);
            Assert.DoesNotContain("terse.nuspec", text, StringComparison.Ordinal);
            Assert.DoesNotContain("terse.dll", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task ReadText_WithAnArchiveEntrySectionPathReadsThatEntrysText()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = archive + "!/tools/net10.0/any/DotnetToolSettings.xml" });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("<Command Name=\"terse\" EntryPoint=\"terse.dll\" Runner=\"dotnet\" />", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task ReadText_WithABinaryArchiveEntry_RefusesItAsBinary()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = archive + "!/tools/net10.0/any/terse.dll" });

            Assert.Contains("looks binary (10 bytes)", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task ReadText_WithAMissingArchiveEntry_NamesTheListingCall()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = archive + "!/lib/missing.xml" });

            Assert.Contains("'lib/missing.xml' is not a file entry of", text, StringComparison.Ordinal);
            Assert.Contains("find_files root=", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task FindFiles_WithARootFileThatIsNotAnArchive_SaysSo()
    {
        var plain = Path.Combine(Path.GetTempPath(), "terse-plain-" + Path.GetRandomFileName() + ".zip");

        await File.WriteAllTextAsync(plain, "not a zip", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("find_files", new() { ["root"] = plain });

            Assert.Contains("is a file but not a zip archive", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(plain);
        }
    }

    [Fact]
    public async Task ReadText_WithAWorkspaceRelativeArchiveUnderADirectoryWithABang_ReadsThatEntrysText()
    {
        const string Folder = "terse-archive-probe!";
        var packed = await PackedArchiveAsync();
        var folder = Path.Combine(TerseServerFixture.FixtureRoot, Folder);

        try
        {
            Directory.CreateDirectory(folder);
            File.Copy(packed, Path.Combine(folder, "pkg.nupkg"));

            var text = await server.CallAsync("read_text", new() { ["path"] = Folder + "/pkg.nupkg!/tools/net10.0/any/DotnetToolSettings.xml" });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("<Command Name=\"terse\" EntryPoint=\"terse.dll\" Runner=\"dotnet\" />", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            File.Delete(packed);
        }
    }

    [Fact]
    public async Task ReadText_OnAnArchiveHeldWithNoReadSharing_AnswersFileLockedForTheReadAndTheListing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows makes FileShare.None a mandatory lock, so only there can a held handle stop a read");
        var archive = await PackedArchiveAsync();

        try
        {
            await using (new FileStream(archive, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var read = await server.CallAsync("read_text", new() { ["path"] = archive + "!/terse.nuspec" });
                var listed = await server.CallAsync("find_files", new() { ["root"] = archive });

                Assert.Contains("ERROR FileLocked", read, StringComparison.Ordinal);
                Assert.Contains("ERROR FileLocked", listed, StringComparison.Ordinal);
                Assert.DoesNotContain("Internal", read + listed, StringComparison.Ordinal);
            }
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task FindFiles_WithAnArchiveRootAndDepth_RefusesTheFoldInsteadOfIgnoringIt()
    {
        var archive = await PackedArchiveAsync();

        try
        {
            var text = await server.CallAsync("find_files", new() { ["root"] = archive, ["depth"] = 1 });

            Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
            Assert.Contains("'depth' was passed with an archive root=", text, StringComparison.Ordinal);
            Assert.Contains("remedy:", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [Fact]
    public async Task FindFiles_WithARootThatDoesNotExist_NamesItsNearestExistingAncestor()
    {
        var missing = Path.Combine(Path.GetTempPath(), "terse-no-such-directory-4b7c", "deeper");

        var text = await server.CallAsync("find_files", new()
        {
            ["glob"] = "*",
            ["root"] = missing,
        });

        Assert.StartsWith("ERROR DocumentNotFound: directory '" + missing + "' does not exist - the nearest existing ancestor is '" + Path.TrimEndingDirectorySeparator(Path.GetTempPath()) + "'", text, StringComparison.Ordinal);
        Assert.DoesNotContain("is not a document in the loaded workspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithElevenFiles_WritesThemUnderOneGateAndRefusesTwentySix()
    {
        var preview = await server.CallAsync("write_text", new() { ["files"] = Batch(11), ["dryRun"] = true });
        var refused = await server.CallAsync("write_text", new() { ["files"] = Batch(26), ["dryRun"] = true });

        Assert.DoesNotContain("ERROR", preview, StringComparison.Ordinal);
        Assert.Contains("terse-batch-probe-11.md", preview, StringComparison.Ordinal);
        Assert.Contains("files carried 26 entries, at most 25 are written in one call", refused, StringComparison.Ordinal);
    }

    private static Dictionary<string, object?>[] Batch(int count) =>
        [.. Enumerable.Range(1, count).Select(index => new Dictionary<string, object?>
        {
            ["path"] = string.Create(CultureInfo.InvariantCulture, $"terse-batch-probe-{index:00}.md"),
            ["content"] = "probe\n",
        })];

    [Fact]
    public async Task WorkspaceStatus_PricesRunTestsWriteTextAndEditText_WithHeadroomUnderTheSchemaCap()
    {
        await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        var text = await server.CallAsync("workspace_status", new() { ["tools"] = true });

        Assert.InRange(Priced(text, "run_tests"), 1, TerseSharp.Core.ToolSurfaceBudget.RunTestsHeadroom);
        Assert.InRange(Priced(text, "write_text"), 1, TerseSharp.Core.ToolSurfaceBudget.WriteTextHeadroom);
        Assert.InRange(Priced(text, "edit_text"), 1, TerseSharp.Core.ToolSurfaceBudget.EditTextHeadroom);
    }

    private static int Priced(string text, string tool)
    {
        var line = text.Split('\n').Select(row => row.Trim()).First(row => row.StartsWith(tool + " ", StringComparison.Ordinal));

        return int.Parse(line.AsSpan(tool.Length + 1), CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task WorkspaceStatus_WithGuards_JudgesEveryCommandInOneCallOneLineEachInInputOrder()
    {
        var answer = await server.CallAsync("workspace_status", new() { ["guards"] = new[] { "grep -rn Submit src/Fixture.Trading/OrderService.cs", "git commit -m \"probe\"" } });
        var refused = await server.CallAsync("workspace_status", new() { ["guards"] = Enumerable.Repeat("git status", 11).ToArray() });
        var verdicts = answer.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.StartsWith("DENIED  ", StringComparison.Ordinal) || line.StartsWith("ALLOWED  ", StringComparison.Ordinal)).ToArray();

        Assert.Equal(2, verdicts.Length);
        Assert.StartsWith("DENIED  grep -rn Submit src/Fixture.Trading/OrderService.cs", verdicts[0], StringComparison.Ordinal);
        Assert.StartsWith("ALLOWED  git commit -m \"probe\"", verdicts[1], StringComparison.Ordinal);
        Assert.DoesNotContain("reason:", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("documents=", answer, StringComparison.Ordinal);
        Assert.Contains("at most 10", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithSeveralPaths_NamesThePathsTheBudgetDidNotReach()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "wide-lines.json", "package.json" },
            ["maxChars"] = 200,
        });

        Assert.Contains("the shared maxChars budget ran out at wide-lines.json - paths=[\"package.json\"] reads the rest in a second call", text, StringComparison.Ordinal);
        Assert.DoesNotContain("raise maxChars, or read the rest", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ABatchRefusedByNameTaken_HoldsTheRestUnderATokenThatLandsWithoutTheDuplicate()
    {
        var refused = await server.CallAsync("add_member", new()
        {
            ["typeSymbolIds"] = new[] { "OrderService", "OrderService" },
            ["declarations"] = new[] { "public int Unused() => 7;", "public int HeldByI857() => 857;" },
            ["dryRun"] = true,
        });
        var token = refused[(refused.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..].Trim();
        var replayed = await server.CallAsync("add_member", new() { ["retryWith"] = token, ["dryRun"] = true });

        Assert.Contains("ERROR NameTaken", refused, StringComparison.Ordinal);
        Assert.Contains("\nretryWith=r", refused, StringComparison.Ordinal);
        Assert.Contains("HeldByI857", replayed, StringComparison.Ordinal);
        Assert.DoesNotContain("NameTaken", replayed, StringComparison.Ordinal);
        Assert.DoesNotContain("Unused() => 7", replayed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithEntriesNamingFilesThatShareAName_PrintsEachSharedNameAsItsRelativePath()
    {
        var nested = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "terse-dup.json");
        var outer = Path.Combine(TerseServerFixture.FixtureRoot, "src", "terse-dup.json");
        var solo = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "terse-solo.json");

        foreach (var file in new[] { nested, outer, solo })
            await File.WriteAllTextAsync(file, "{ \"probe\": 1 }", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["oldText"] = "1", ["newText"] = "2", ["path"] = "src/Fixture.Trading/terse-dup.json" },
                    new Dictionary<string, object?> { ["oldText"] = "1", ["newText"] = "3", ["path"] = "src/terse-dup.json" },
                    new Dictionary<string, object?> { ["oldText"] = "1", ["newText"] = "4", ["path"] = "src/Fixture.Trading/terse-solo.json" },
                },
            });

            Assert.Equal(
                string.Create(CultureInfo.InvariantCulture, $"{Path.Combine("src", "Fixture.Trading", "terse-dup.json")}  changedLines=1  edits=1/1\n{Path.Combine("src", "terse-dup.json")}  changedLines=1  edits=1/1\nterse-solo.json  changedLines=1  edits=1/1"),
                text);
        }
        finally
        {
            File.Delete(nested);
            File.Delete(outer);
            File.Delete(solo);
        }
    }

    [Fact]
    public async Task SearchSymbols_WithADirectorySectionPathKeepsOnlyTheDeclarationsUnderItAndNeverFallsBackToMetadata()
    {
        var label = Path.Combine("src", "Fixture.Trading");
        var scoped = await server.CallAsync("search_symbols", new() { ["query"] = "OrderService", ["path"] = "src/Fixture.Trading" });
        var empty = await server.CallAsync("search_symbols", new() { ["query"] = "StringBuilder", ["path"] = "src/Fixture.Trading" });

        Assert.DoesNotContain("DocumentNotFound", scoped, StringComparison.Ordinal);
        Assert.Contains("T:Fixture.Trading.OrderService", scoped, StringComparison.Ordinal);
        Assert.Contains("scope path=" + label, scoped, StringComparison.Ordinal);
        Assert.StartsWith("0 symbols", empty, StringComparison.Ordinal);
        Assert.Contains("no declaration under " + label, empty, StringComparison.Ordinal);
        Assert.DoesNotContain("from referenced assemblies", empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithAProjectNameSectionPathScopesToThatProjectAndAnUnknownOneNamesTheClosestProject()
    {
        var byProject = await server.CallAsync("search_symbols", new() { ["query"] = "OrderService", ["path"] = "Fixture.Trading" });
        var unknown = await server.CallAsync("search_symbols", new() { ["query"] = "OrderService", ["path"] = "Fixture.Tradng" });

        Assert.Contains("T:Fixture.Trading.OrderService", byProject, StringComparison.Ordinal);
        Assert.Contains("scope path=", byProject, StringComparison.Ordinal);
        Assert.Contains("ERROR DocumentNotFound", unknown, StringComparison.Ordinal);
        Assert.Contains("the closest project is Fixture.Trading", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithMoreThanTwentySymbolIds_NamesTheRestInAPartialNextCall()
    {
        var ids = Enumerable.Repeat("OrderService", 20).Append("OrderBook").ToArray();
        var text = await server.CallAsync("get_type_outline", new() { ["symbolIds"] = ids, ["signatures"] = false });

        Assert.StartsWith("20 types", text, StringComparison.Ordinal);
        Assert.Contains("PARTIAL 20 of 21 symbolIds answered", text, StringComparison.Ordinal);
        Assert.Contains("get_type_outline symbolIds=", text, StringComparison.Ordinal);
        Assert.Contains("\"OrderBook\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithScope_KeepsOneHalfAndCountsWhatItHid()
    {
        var both = await server.CallAsync("find_usages", new() { ["symbolId"] = "OrderService" });
        var src = await server.CallAsync("find_usages", new() { ["symbolId"] = "OrderService", ["scope"] = "src" });
        var test = await server.CallAsync("find_usages", new() { ["symbolId"] = "OrderService", ["scope"] = "test" });
        var withImpact = await server.CallAsync("find_usages", new() { ["symbolId"] = "OrderService", ["scope"] = "src", ["impact"] = true });

        Assert.DoesNotContain("ERROR", src, StringComparison.Ordinal);
        Assert.Equal(both.Split('\n')[0], src.Split('\n')[0]);
        Assert.StartsWith("0 usages", test, StringComparison.Ordinal);
        Assert.Contains("scope=test hid ", test, StringComparison.Ordinal);
        Assert.Contains("ERROR InvalidArgument", withImpact, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithInherited_OutlinesEveryBaseClassButObject()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:System.IO.MemoryStream", ["inherited"] = true, ["contains"] = "CopyTo" });
        var plain = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:System.IO.MemoryStream", ["contains"] = "CopyTo" });

        Assert.Contains("inherited from T:System.IO.Stream", text, StringComparison.Ordinal);
        Assert.DoesNotContain("inherited from T:System.Object", text, StringComparison.Ordinal);
        Assert.DoesNotContain("inherited from", plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithVerbose_IsRefusedWithASteerToReadText()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderBook.cs", ["verbose"] = true });

        Assert.Contains("unrecognized verbose", text, StringComparison.Ordinal);
        Assert.Contains("read_text path=<file> verbose=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SameMeaningSpellings_BindToTheirCanonicalParameter()
    {
        var lines = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["lines"] = "1-3" });
        var range = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs", ["range"] = "1-3" });
        var globs = await server.CallAsync("find_files", new() { ["globs"] = new[] { "src/**/*.cs" } });
        var patterns = await server.CallAsync("find_files", new() { ["patterns"] = new[] { "src/**/*.cs" } });

        Assert.DoesNotContain("ERROR", range, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", patterns, StringComparison.Ordinal);
        Assert.Equal(lines.Split('\n')[0], range.Split('\n')[0]);
        Assert.Equal(globs.Split('\n')[0], patterns.Split('\n')[0]);
    }

    [Fact]
    public async Task BatchedReads_CountOnlyTheEntriesTheyAnswered()
    {
        string[] mixed = ["src/Fixture.Trading/OrderBook.cs", "src/Fixture.Trading/Missing.cs"];
        var outline = await server.CallAsync("get_file_outline", new() { ["paths"] = mixed, ["signatures"] = false });
        var historical = await server.CallAsync("get_file_outline", new() { ["paths"] = mixed, ["ref"] = "HEAD", ["signatures"] = false });
        var xaml = await server.CallAsync("xaml_validate", new() { ["paths"] = new[] { "Missing1.xaml", "Missing2.xaml" } });

        Assert.StartsWith("1/2 files", outline, StringComparison.Ordinal);
        Assert.StartsWith("1/2 files", historical, StringComparison.Ordinal);
        Assert.StartsWith("0/2 files", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WhenTheBudgetAndTheSpillBothFire_NeverClaimsMoreThanItRendered()
    {
        var paths = new[] { "src/Fixture.Trading/OrderBook.cs" }
            .Concat(Enumerable.Range(1, 11).Select(index => string.Create(CultureInfo.InvariantCulture, $"src/Fixture.Trading/Missing{index:00}.cs")))
            .ToArray();
        var text = await server.CallAsync("read_text", new() { ["paths"] = paths, ["lines"] = "1-200", ["maxChars"] = 200 });

        Assert.StartsWith("1/12 files", text, StringComparison.Ordinal);
        Assert.DoesNotContain("PARTIAL 10 of 12", text, StringComparison.Ordinal);
        Assert.Contains("Missing11.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithASectionPathWhoseChildIsAbsent_CreatesItAtTheEndOfTheParentAndAppendsIntoItOnceItExists()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "subsection-probe.md");
        const string Probe = "src/Fixture.Trading/subsection-probe.md";
        const string SectionPath = "## [Unreleased] > ### Fixed";

        await File.WriteAllTextAsync(full, "# Changelog\n\n## [Unreleased]\n\n### Added\n\n- added\n\n## [1.0.0]\n\n### Fixed\n\n- old\n", TestContext.Current.CancellationToken);

        try
        {
            var created = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["section"] = SectionPath, ["place"] = "append", ["newText"] = "- first fix" });
            var appended = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["section"] = SectionPath, ["place"] = "append", ["newText"] = "- second fix" });
            var after = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", created, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", appended, StringComparison.Ordinal);
            Assert.Equal(
                "# Changelog\n\n## [Unreleased]\n\n### Added\n\n- added\n\n### Fixed\n\n- first fix\n- second fix\n\n## [1.0.0]\n\n### Fixed\n\n- old\n",
                after.ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task EditText_WithASectionPathWhoseChildIsAbsentAndNoPlace_IsRefusedByNameAndWritesNothing()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "subsection-refusal-probe.md");
        const string Before = "## [Unreleased]\n\n### Added\n\n- added\n";

        await File.WriteAllTextAsync(full, Before, TestContext.Current.CancellationToken);

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/subsection-refusal-probe.md",
                ["section"] = "## [Unreleased] > ### Fixed",
                ["newText"] = "### Fixed\n\n- fix",
            });

            Assert.Contains("no section titled '### Fixed' under '## [Unreleased]'", refused, StringComparison.Ordinal);
            Assert.Contains("place=append", refused, StringComparison.Ordinal);
            Assert.Equal(Before, (await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task EditText_AppendingANewTextThatOpensWithAHeading_KeepsOneBlankLineAboveIt()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "heading-append-probe.md");

        await File.WriteAllTextAsync(full, "## [Unreleased]\n\n### Added\n\n- added\n\n## [1.0.0]\n", TestContext.Current.CancellationToken);

        try
        {
            await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/heading-append-probe.md",
                ["section"] = "## [Unreleased]",
                ["place"] = "append",
                ["newText"] = "### Changed\n\n- changed",
            });

            var after = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

            Assert.Equal("## [Unreleased]\n\n### Added\n\n- added\n\n### Changed\n\n- changed\n\n## [1.0.0]\n", after.ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task EditText_ABatchWhoseOtherEntryInsertsADeeperCopyOfTheAnchor_TakesTheLineAtTheAnchorsOwnIndent()
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "own-indent-probe.md");

        await File.WriteAllTextAsync(full, "# Probe\n\n    first();\n    last();\n", TestContext.Current.CancellationToken);

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = "src/Fixture.Trading/own-indent-probe.md",
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["oldText"] = "    last();", ["newText"] = "    last();\n        first();" },
                    new Dictionary<string, object?> { ["oldText"] = "    first();", ["newText"] = "    first(1);" },
                },
            });

            var after = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("edits=2/2", applied, StringComparison.Ordinal);
            Assert.Equal("# Probe\n\n    first(1);\n    last();\n        first();\n", after.ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(full);
        }
    }
}
