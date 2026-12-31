using System.Text;
using TerseSharp.Core;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class FileToolsE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task ReadText_WithALineRange_ReturnsOnlyThoseLines()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["startLine"] = 2,
            ["endLine"] = 3,
        });

        var lines = text.Split('\n');

        Assert.Equal("2 lines", lines[0]);
        Assert.StartsWith("2: ", lines[1], StringComparison.Ordinal);
        Assert.Equal(3, lines.Length);
        Assert.DoesNotContain("3: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1: {", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnAWholeFileWithBlankLines_NeverClaimsItTruncated()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["startLine"] = 1,
        });

        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        Assert.Contains("namespace Fixture.Trading;", text, StringComparison.Ordinal);
        Assert.Contains("TotalVolume", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_MatchesTheGlobAndExcludesBuildOutput()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "*.csproj" });

        Assert.Contains("Fixture.Trading.csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("obj", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithADirectoryGlob_MatchesOnTheRelativePath()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/Views/*.xaml" });

        Assert.Contains("OrderView.xaml", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Order.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("appsettings.json", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithADirectoryGlobThatMatchesNothing_ReportsNoneRatherThanFailing()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/NoSuchFolder/*.cs" });

        Assert.Contains("0 files", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithADirectoryGlob_SearchesOnlyThatSubtree()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["pattern"] = "Button",
            ["glob"] = "**/Views/OrderView.xaml",
        });

        Assert.Contains("OrderView.xaml", text, StringComparison.Ordinal);
        Assert.DoesNotContain(".cs:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_TagsTheResponseHeuristicOnceInsteadOfEveryRecord()
    {
        var text = await server.CallAsync("search_text", new() { ["pattern"] = "Order", ["glob"] = "*.cs" });

        var tagged = text.Split('\n').Count(line => line.Contains("HEURISTIC", StringComparison.Ordinal));
        var records = text.Split('\n').Count(line => line.Contains(".cs:", StringComparison.Ordinal));

        Assert.Equal(1, tagged);
        Assert.True(records > 1, text);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_MatchesAPattern()
    {
        var text = await server.CallAsync("search_regex", new() { ["pattern"] = @"public\s+sealed\s+record", ["glob"] = "*.cs" });

        Assert.Contains("Order.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_LocatesABinaryFile()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "*.png" });

        Assert.Contains("logo.png", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 files", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_SkipsBinaryFilesThatFindFilesStillLists()
    {
        var text = await server.CallAsync("search_text", new() { ["pattern"] = "PNG" });

        Assert.DoesNotContain("logo.png", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_ForAMissingFile_ReturnsDocumentNotFound()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "nope.json" });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
    }

    private async Task<int> PathIndexHitsAsync() => PathIndexHits(await server.CallAsync("workspace_status", new() { ["verbose"] = true }));

    [Fact]
    public async Task FindFiles_AskedTwice_AnswersTheSecondCallFromThePathIndex()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await server.CallAsync("find_files", new() { ["glob"] = "*.csproj" });

            await PathIndexHitsAsync();

            var before = await PathIndexHitsAsync();
            var idle = await PathIndexHitsAsync();

            await server.CallAsync("find_files", new() { ["glob"] = "*.json" });

            if (await PathIndexHitsAsync() - idle == idle - before + 1)
                return;

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Fail("a repeat find_files was never answered from the path index across 10 paced attempts - every pair saw an index rebuild or no hit");
    }

    private static int PathIndexHits(string status)
    {
        const string Marker = "paths(hit=";

        Assert.Contains(Marker, status, StringComparison.Ordinal);

        var counter = status.AsSpan(status.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length);

        return int.Parse(counter[..counter.IndexOf(' ')], CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task FindFiles_WithStamps_AppendsAUtcWriteTimeAndByteLengthPerFile()
    {
        var plain = await server.CallAsync("find_files", new() { ["glob"] = "*.csproj" });
        var stamped = await server.CallAsync("find_files", new() { ["glob"] = "*.csproj", ["stamps"] = true });

        Assert.DoesNotContain("Z  ", plain, StringComparison.Ordinal);
        var line = Assert.Single(
            stamped.Split('\n'),
            candidate => candidate.Contains("Fixture.Trading.csproj", StringComparison.Ordinal));
        var columns = line.Split("  ", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, columns.Length);
        Assert.EndsWith("Fixture.Trading.csproj", columns[0], StringComparison.Ordinal);
        Assert.True(DateTime.TryParseExact(
            columns[1],
            "yyyy-MM-ddTHH:mm:ssZ",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out _));
        Assert.True(long.Parse(columns[2], CultureInfo.InvariantCulture) > 0);
    }

    [Fact]
    public async Task SearchText_WithExclude_DropsTheMatchesTheGlobCannotLeaveOut()
    {
        var all = await server.CallAsync("search_text", new() { ["query"] = "OrderService", ["glob"] = "**/*.cs" });
        var kept = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderService",
            ["glob"] = "**/*.cs",
            ["exclude"] = "**/OrderRouter.cs",
        });

        Assert.Contains("5 matches", all, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", all, StringComparison.Ordinal);
        Assert.Contains("3 matches", kept, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", kept, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderRouter.cs", kept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnAWholeCsFile_AnswersTheOutlineAndNamesTheOptInForTheText()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.Contains("OrderService.Submit", text, StringComparison.Ordinal);
        Assert.Contains("read_text verbose=true for the text", text, StringComparison.Ordinal);
        Assert.DoesNotContain("repository.Submit(order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnACsFileWithVerbose_StillReturnsTheText()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["verbose"] = true,
        });

        Assert.Contains("repository.Submit(order)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("this is the outline", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnACsFileWithALineRange_StillReturnsThoseLines()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["startLine"] = 11,
            ["endLine"] = 11,
        });

        Assert.Contains("repository.Submit(order)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("this is the outline", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_OnACsFileThatIsNotAWorkspaceDocument_StillReturnsItsText()
    {
        const string Loose = "terse-loose-file.cs";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Loose,
            ["content"] = "// belongs to no project\nclass Loose;\n",
            ["force"] = true,
        });
        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = Loose });

            Assert.Contains("belongs to no project", text, StringComparison.Ordinal);
            Assert.DoesNotContain("this is the outline", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Loose, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task ReadText_OnANonCsFile_IsUnaffected()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json" });

        Assert.Contains("MaxVolume", text, StringComparison.Ordinal);
        Assert.DoesNotContain("this is the outline", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithTracked_ListsOnlyWhatGitTracks()
    {
        const string Probe = "terse-untracked-probe.txt";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "probe\n" });
        try
        {
            var loose = await server.CallAsync("find_files", new() { ["glob"] = "**/*.txt" });
            var trackedText = await server.CallAsync("find_files", new() { ["glob"] = "**/*.txt", ["tracked"] = true });
            var trackedCode = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["tracked"] = true });

            Assert.Contains(Probe, loose, StringComparison.Ordinal);
            Assert.DoesNotContain(Probe, trackedText, StringComparison.Ordinal);
            Assert.Contains("OrderService.cs", trackedCode, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", trackedCode, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task ReadText_WhenAMarkdownReadIsClipped_NamesHeadingsAndSectionBesideTheNextLine()
    {
        const string Probe = "terse-long-probe.md";
        var content = string.Join(
            "\n",
            Enumerable.Range(0, 400).Select(index => index % 50 is 0
                ? "## Section " + index.ToString(CultureInfo.InvariantCulture)
                : "body line " + index.ToString(CultureInfo.InvariantCulture)));

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content });
        try
        {
            var clipped = await server.CallAsync("read_text", new() { ["path"] = Probe, ["maxLines"] = 20 });

            Assert.Contains("next: startLine=21", clipped, StringComparison.Ordinal);
            Assert.Contains("headings=true", clipped, StringComparison.Ordinal);
            Assert.Contains("section=", clipped, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task SearchRegex_WithAPatternThatCanStartOnTheBlankLineAbove_LeavesNoRecordWithoutAPayload()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["pattern"] = @"^\s*(public|internal|private)\s+[\w<>\[\],\? ]+\s+(\w+)\s*\(",
            ["glob"] = "src/**/*.cs",
            ["maxResults"] = 200,
        });

        var records = text.Split('\n').Where(Record).ToArray();

        Assert.NotEmpty(records);
        Assert.All(records, record => Assert.NotEqual(string.Empty, Payload(record)));
    }

    private static bool Record(string line) => line.Contains(".cs:", StringComparison.Ordinal);

    private const string RecordSeparator = "  ";

    private static string Payload(string record) =>
        record[(record.IndexOf(RecordSeparator, StringComparison.Ordinal) + RecordSeparator.Length)..].Trim();

    [Fact]
    public async Task SearchRegex_WithMatchesOnly_PrintsTheMatchedSpanInsteadOfTheWholeLine()
    {
        var lines = await server.CallAsync("search_regex", new()
        {
            ["pattern"] = @"public\s+sealed\s+record\s+\w+",
            ["glob"] = "src/**/*.cs",
        });

        var spans = await server.CallAsync("search_regex", new()
        {
            ["pattern"] = @"public\s+sealed\s+record\s+\w+",
            ["glob"] = "src/**/*.cs",
            ["matchesOnly"] = true,
        });

        var first = spans.Split('\n').First(Record);

        Assert.Contains("record Order", spans, StringComparison.Ordinal);
        Assert.DoesNotContain("(", Payload(first), StringComparison.Ordinal);
        Assert.Contains("(", lines, StringComparison.Ordinal);
        Assert.True(spans.Length < lines.Length, spans);
    }

    [Fact]
    public async Task SearchRegex_WithMatchesOnlyAndUnique_CollapsesTheDistinctMatchedValues()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["query"] = @"namespace Fixture\.Trading;",
            ["glob"] = "src/**/*.cs",
            ["matchesOnly"] = true,
            ["unique"] = true,
        });

        var records = text.Split('\n').Where(Record).ToArray();

        Assert.Single(records);
        Assert.Equal("namespace Fixture.Trading;", Payload(records[0]).Split("  x")[0]);
    }

    [Fact]
    public async Task SearchText_WithSeveralQueries_TagsEveryRecordWithTheQueryThatMatchedIt()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "TotalVolume", "namespace Fixture.Trading" },
            ["glob"] = "src/Fixture.Trading/OrderBook.cs",
        });

        var lines = text.Split('\n');

        Assert.Contains(lines, line => line.Contains("OrderBook.cs:33", StringComparison.Ordinal) && line.Contains("  q1 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("OrderBook.cs:1", StringComparison.Ordinal) && line.Contains("  q2 ", StringComparison.Ordinal));
        Assert.DoesNotContain("q1=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithASingleQueriesEntry_IsByteIdenticalToTheQueryForm()
    {
        var batched = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "Order" },
            ["glob"] = "*.cs",
        });

        var single = await server.CallAsync("search_text", new()
        {
            ["query"] = "Order",
            ["glob"] = "*.cs",
        });

        Assert.Equal(single, batched);
        Assert.DoesNotContain("q1=", batched, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithMoreQueriesThanOnePassAnswers_IsRefusedNamingTheCap()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["queries"] = Enumerable.Range(0, 11).Select(index => index.ToString(CultureInfo.InvariantCulture)).ToArray(),
        });

        var withQuery = await server.CallAsync("search_text", new()
        {
            ["query"] = "alpha",
            ["queries"] = Enumerable.Range(0, 10).Select(index => index.ToString(CultureInfo.InvariantCulture)).ToArray(),
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("11 patterns were requested - query plus queries", text, StringComparison.Ordinal);
        Assert.Contains("11 patterns were requested - query plus queries", withQuery, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithSeveralQueries_ReportsBothPatternsInOnePass()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["queries"] = new[] { @"public\s+sealed\s+record", @"namespace\s+Fixture" },
            ["glob"] = "src/Fixture.Trading/Order.cs",
        });

        Assert.Contains("  q1 ", text, StringComparison.Ordinal);
        Assert.Contains("  q2 ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithABlankQueriesEntry_IsRefusedRatherThanSearchingEverything()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "OrderBook", "" },
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("blank entry", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_OnALargeFileWithTwoFarApartEdits_ReportsTheChangedLinesTheDiffShows()
    {
        const string Relative = "changed-lines-probe.txt";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, Relative);
        var content = string.Join('\n', Enumerable.Range(0, 3000).Select(index => "line " + index.ToString(CultureInfo.InvariantCulture)));

        try
        {
            await server.CallAsync("write_text", new() { ["path"] = Relative, ["content"] = content });

            var text = await server.CallAsync("edit_text", new()
            {
                ["path"] = Relative,
                ["edits"] = new object[]
                {
                new Dictionary<string, object?> { ["oldText"] = "\nline 5\n", ["newText"] = "\nline 5 changed\n" },
                new Dictionary<string, object?> { ["oldText"] = "\nline 2500\n", ["newText"] = "\nline 2500 changed\n" },
                },
            });

            var reported = text.Split('\n').Single(line => line.Contains("changedLines=", StringComparison.Ordinal));

            Assert.Equal("2", reported.Split("changedLines=", StringSplitOptions.None)[1].Split(' ')[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SearchText_WithTwoQueriesMatchingTheSameLine_TagsThatRecordWithBothInQueryOrder()
    {
        var separate = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderService",
            ["glob"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        var batched = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "private readonly", "OrderService" },
            ["glob"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        var swapped = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "OrderService", "private readonly" },
            ["glob"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        var shared = batched.Split('\n').Single(line => line.Contains("OrderRouter.cs:5", StringComparison.Ordinal));
        var sharedSwapped = swapped.Split('\n').Single(line => line.Contains("OrderRouter.cs:5", StringComparison.Ordinal));

        Assert.Contains("OrderRouter.cs:5", separate, StringComparison.Ordinal);
        Assert.Contains("  q1,q2 ", shared, StringComparison.Ordinal);
        Assert.Contains("  q1,q2 ", sharedSwapped, StringComparison.Ordinal);
        Assert.DoesNotContain("q2,q1", swapped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithTwoQueriesMatchingTheSameLine_TagsThatRecordWithBoth()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["queries"] = new[] { @"public\s+sealed", @"class\s+OrderService" },
            ["glob"] = "src/Fixture.Trading/OrderService.cs",
        });

        Assert.Contains("  q1,q2 ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithBytes_ReportsTheSameByteLengthThatFindFilesStampsDoes()
    {
        const string ProjectPath = "src/Fixture.Trading/Fixture.Trading.csproj";

        var stamped = await server.CallAsync("find_files", new() { ["glob"] = ProjectPath, ["stamps"] = true });
        var read = await server.CallAsync("read_text", new() { ["path"] = ProjectPath, ["bytes"] = true });
        var length = stamped.Split("  ", StringSplitOptions.RemoveEmptyEntries)[^1].Trim();

        Assert.StartsWith("1 files", stamped, StringComparison.Ordinal);
        Assert.True(int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes));
        Assert.True(bytes > 0);
        Assert.Contains("\nbytes=" + length, read, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithBytesOnAWholeCSharpRead_ReportsThemBesideTheOutlineSteer()
    {
        const string SourcePath = "src/Fixture.Trading/OrderService.cs";

        var stamped = await server.CallAsync("find_files", new() { ["glob"] = SourcePath, ["stamps"] = true });
        var text = await server.CallAsync("read_text", new() { ["path"] = SourcePath, ["bytes"] = true });
        var length = stamped.Split("  ", StringSplitOptions.RemoveEmptyEntries)[^1].Trim();

        Assert.Contains("outline, not file text", text, StringComparison.Ordinal);
        Assert.Contains("\nbytes=" + length, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithoutBytes_ReportsNoByteLength()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/Fixture.Trading.csproj",
        });

        Assert.DoesNotContain("bytes=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithBytesOverSeveralPaths_ReportsTheLengthOfEachEntry()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "src/Fixture.Trading/Fixture.Trading.csproj", "tests/Fixture.Trading.Tests/Fixture.Trading.Tests.csproj" },
            ["bytes"] = true,
        });

        Assert.Equal(2, text.Split('\n').Count(line => line.StartsWith("bytes=", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ReadText_WithBytesOnAHeadingMapAndASection_ReportsThemOnBothShapes()
    {
        var path = Path.Combine(TerseServerFixture.RepositoryRoot, "CHANGELOG.md");
        var headings = await server.CallAsync("read_text", new() { ["path"] = path, ["headings"] = true, ["bytes"] = true });
        var section = await server.CallAsync("read_text", new() { ["path"] = path, ["section"] = "## [Unreleased]", ["bytes"] = true });

        Assert.Contains("sections", headings, StringComparison.Ordinal);
        Assert.Matches("\nbytes=[1-9][0-9]*", headings);
        Assert.Matches("\nbytes=[1-9][0-9]*", section);
    }

    [Fact]
    public async Task ReadText_WithBytesOnAnEmptyCSharpDocument_StillReportsBytesZero()
    {
        const string Probe = "src/Fixture.Trading/EmptyProbe.cs";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = string.Empty,
            ["allowEmpty"] = true,
            ["force"] = true,
        });

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = Probe, ["bytes"] = true });

            Assert.Contains("outline, not file text", text, StringComparison.Ordinal);
            Assert.Contains("\nbytes=0", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task FindFiles_WithNameAlone_MatchesAFileNameSubstringWithNoGlobToGetRight()
    {
        var text = await server.CallAsync("find_files", new() { ["name"] = "orderrouter" });

        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithNameBesideAGlob_FiltersWhatTheGlobSelected()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/*.csproj", ["name"] = "Tests" });

        Assert.Contains("Fixture.Trading.Tests.csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Fixture.Trading.csproj\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithAGlobThatMatchedNothing_NamesTheNameParameterInstead()
    {
        var text = await server.CallAsync("find_files", new() { ["glob"] = "**/*.nosuchextension" });

        Assert.StartsWith("0 files", text, StringComparison.Ordinal);
        Assert.Contains("pass name=<text> to match a file name substring instead of a glob", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithNoGlobNameRootOrDepth_IsRefusedNamingTheShapeListing()
    {
        var text = await server.CallAsync("find_files", []);

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("neither 'glob' nor 'name' was supplied", text, StringComparison.Ordinal);
        Assert.Contains("'name' to match a file name substring", text, StringComparison.Ordinal);
        Assert.Contains("depth=1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithOnlyRootOrOnlyDepth_ListsEveryFileInsteadOfAskingForAGlob()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-ls-" + Path.GetRandomFileName());
        Directory.CreateDirectory(Path.Combine(outside, "nested"));
        await File.WriteAllTextAsync(Path.Combine(outside, "top.txt"), "a", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outside, "nested", "one.txt"), "b", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outside, "nested", "two.txt"), "c", TestContext.Current.CancellationToken);

        try
        {
            var listed = await server.CallAsync("find_files", new() { ["root"] = outside });
            var folded = await server.CallAsync("find_files", new() { ["root"] = outside, ["depth"] = 1 });
            var shape = await server.CallAsync("find_files", new() { ["depth"] = 1 });

            Assert.StartsWith("3 files", listed, StringComparison.Ordinal);
            Assert.Contains("top.txt", listed, StringComparison.Ordinal);
            Assert.Contains("two.txt", listed, StringComparison.Ordinal);
            Assert.Contains("nested/**  x2 files", folded, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", shape, StringComparison.Ordinal);
            Assert.Contains("notes.md", shape, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(outside);
        }
    }

    [Fact]
    public async Task ReadText_WithColumns_ProjectsTheMarkdownTableDownToThem()
    {
        var whole = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["verbose"] = true });
        var projected = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding" });

        Assert.Contains("rows", projected.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("first row", projected, StringComparison.Ordinal);
        Assert.DoesNotContain("read_text", projected, StringComparison.Ordinal);
        Assert.True(projected.Length * 2 < whole.Length, "columns= did not cost less than the whole file: " + projected);
    }

    [Fact]
    public async Task ReadText_WithAColumnTheTableDoesNotDeclare_NamesTheColumnsItHas()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Severity" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("Finding", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithPathInsteadOfGlob_AnswersTheSameRecords()
    {
        var byGlob = await server.CallAsync("search_text", new() { ["query"] = "OrderService", ["glob"] = "**/*.cs" });
        var byPath = await server.CallAsync("search_text", new() { ["query"] = "OrderService", ["path"] = "**/*.cs" });

        Assert.DoesNotContain("ERROR", byPath, StringComparison.Ordinal);
        Assert.Equal(byGlob, byPath);
    }

    [Fact]
    public async Task WriteText_WithRef_RestoresTheFileFromThatRevision()
    {
        var original = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["verbose"] = true });

        try
        {
            var damaged = await server.CallAsync("write_text", new()
            {
                ["path"] = "appsettings.json",
                ["content"] = "{ \"damaged\": true }\n",
                ["overwrite"] = true,
            });

            Assert.DoesNotContain("ERROR", damaged, StringComparison.Ordinal);

            var restored = await server.CallAsync("write_text", new() { ["path"] = "appsettings.json", ["ref"] = "HEAD" });
            var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["verbose"] = true });

            Assert.DoesNotContain("ERROR", restored, StringComparison.Ordinal);
            Assert.DoesNotContain("damaged", text, StringComparison.Ordinal);
            Assert.Equal(original, text);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = "appsettings.json", ["ref"] = "HEAD" });
        }
    }

    [Fact]
    public async Task WriteText_WithRefAndFiles_RefusesInsteadOfIgnoringTheRef()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["ref"] = "HEAD",
            ["files"] = new[] { new Dictionary<string, object?> { ["path"] = "appsettings.json", ["content"] = "{}" } },
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_WithRefAndContent_RefusesInsteadOfPickingOne()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "appsettings.json",
            ["ref"] = "HEAD",
            ["content"] = "{}",
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_OfHtmlEscapedMarkup_WarnsThatItIsNotMarkup()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/Fixture.Trading.csproj",
            ["content"] = "&lt;Project Sdk=&quot;Microsoft.NET.Sdk&quot;&gt;&lt;/Project&gt;\n",
            ["overwrite"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("WARNING", text, StringComparison.Ordinal);
        Assert.Contains("&lt;", text, StringComparison.Ordinal);
        Assert.Contains("write_text ref=HEAD", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithColumnsAndASection_ProjectsOnlyThatSectionsTable()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["section"] = "## Open", ["columns"] = "Finding" });

        Assert.StartsWith("3 rows", text, StringComparison.Ordinal);
        Assert.Contains("**F1** first row", text, StringComparison.Ordinal);
        Assert.DoesNotContain("**F0** older row", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithColumnsAndMaxLines_ReportsWhatItTruncated()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding", ["maxLines"] = 2 });

        Assert.StartsWith("2/4 rows truncated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("**F0** older row", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithOneKnownAndOneUnknownColumn_RefusesNamingOnlyTheUnknownOne()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding,Severity" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("columns=Severity names no column", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithColumnsAndHeadings_RefusesRatherThanIgnoringOne()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding", ["headings"] = true });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("headings=true and columns=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithColumnsAndASectionThatLacksTheColumn_NamesTheSectionItScannedAndTheWayOut()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["section"] = "## Open", ["columns"] = "Outcome" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("## Open", text, StringComparison.Ordinal);
        Assert.Contains("drop section=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithColumnsAndALineRange_RefusesRatherThanIgnoringTheRange()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding", ["startLine"] = 15, ["endLine"] = 19 });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("startLine=", text, StringComparison.Ordinal);
        Assert.Contains("section=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryGlobTakingTool_ExpandsABraceExpansionIntoItsAlternatives()
    {
        var files = await server.CallAsync("find_files", new() { ["glob"] = "**/*.{cs,md}", ["maxResults"] = 200 });
        var searched = await server.CallAsync("search_text", new() { ["query"] = "OrderService", ["glob"] = "**/*.{cs,md}" });
        var excluded = await server.CallAsync("search_text", new() { ["query"] = "OrderService", ["exclude"] = "**/{bin,obj}/**" });
        var changed = await server.CallAsync("changed_files", new() { ["exclude"] = "**/*.{md,yml}" });

        foreach (var text in new[] { files, searched, excluded, changed })
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);

        Assert.Contains("OrderService.cs", files, StringComparison.Ordinal);
        Assert.Contains("notes.md", files, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", searched, StringComparison.Ordinal);

        var onlyMarkdown = await server.CallAsync("find_files", new() { ["glob"] = "**/*.{md}" });

        Assert.Contains("notes.md", onlyMarkdown, StringComparison.Ordinal);
        Assert.DoesNotContain(".cs", onlyMarkdown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_CreatingACSharpFileInASubdirectory_LandsItThereRatherThanInTheProjectRoot()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        var project = await File.ReadAllBytesAsync(solution.ProjectPath, TestContext.Current.CancellationToken);

        var text = await solution.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/Alpha/Introduced.cs",
            ["content"] = "namespace Fixture.Trading.Alpha;\n\npublic sealed class Introduced\n{\n    public int Value => 41;\n}\n",
            ["force"] = true,
        });

        var nested = Path.Combine(solution.ProjectDirectory, "Alpha", "Introduced.cs");
        var flattened = Path.Combine(solution.ProjectDirectory, "Introduced.cs");

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("Alpha", "Introduced.cs"), text, StringComparison.Ordinal);
        Assert.False(File.Exists(flattened), "write_text flattened the path onto the project root: " + flattened);
        Assert.True(File.Exists(nested), "write_text reported a nested path it never wrote: " + nested);

        Assert.Equal(project, await File.ReadAllBytesAsync(solution.ProjectPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadText_ForASectionWithMoreThanOneSubsection_StopsAtTheNextSectionOfItsOwnLevel()
    {
        const string Probe = "src/Fixture.Trading/section-probe.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Notes\n\n## [Unreleased]\n\n### Added\n\n- one\n\n### Fixed\n\n- two\n\n## [1.0.0]\n\n- shipped\n",
        });

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = Probe, ["section"] = "## [Unreleased]" });

            Assert.Contains("- one", text, StringComparison.Ordinal);
            Assert.Contains("- two", text, StringComparison.Ordinal);
            Assert.DoesNotContain("## [1.0.0]", text, StringComparison.Ordinal);
            Assert.DoesNotContain("- shipped", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task SearchText_WithMatchesOnly_RefusesAndNamesSearchRegex()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderService",
            ["glob"] = "**/*.cs",
            ["matchesOnly"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("search_regex", text, StringComparison.Ordinal);
        Assert.Contains("countOnly=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithCountOnly_AnswersOneLinePerFileAndNoMatchedText()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "TwinAlpha",
            ["glob"] = "**/Twin*.cs",
            ["countOnly"] = true,
        });

        Assert.Contains("TwinAlpha.cs  1", text, StringComparison.Ordinal);
        Assert.Contains("1 matching lines", text, StringComparison.Ordinal);
        Assert.DoesNotContain("public sealed class", text, StringComparison.Ordinal);
        Assert.DoesNotContain("TwinBravo.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithCountOnlyAndSeveralQueries_TagsEachCount()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "TwinAlpha", "Count" },
            ["glob"] = "**/TwinAlpha.cs",
            ["countOnly"] = true,
        });

        Assert.Contains("TwinAlpha.cs", text, StringComparison.Ordinal);
        Assert.Contains("q1=1", text, StringComparison.Ordinal);
        Assert.Contains("q2=1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithCountOnlyBesideUnique_RefusesRatherThanDroppingIt()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "TwinAlpha",
            ["countOnly"] = true,
            ["unique"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("countOnly", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithHeadingsAndMaxLines_TruncatesTheHeadingMapAndSaysSo()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "headings.md",
            ["headings"] = true,
            ["maxLines"] = 2,
        });

        Assert.Contains("2/6 sections truncated", text, StringComparison.Ordinal);
        Assert.Contains("maxLines= or maxLevel=", text, StringComparison.Ordinal);
        Assert.Contains("# Heading map", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bravo", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithHeadingsAndMaxLevel_DropsTheDeeperHeadingsAndKeepsGitHubAnchors()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "headings.md",
            ["headings"] = true,
            ["maxLevel"] = 2,
        });

        Assert.Contains("4 sections", text, StringComparison.Ordinal);
        Assert.Contains("## Alpha  #alpha", text, StringComparison.Ordinal);
        Assert.Contains("## Bravo  #bravo", text, StringComparison.Ordinal);
        Assert.Contains("## Detail  #detail-2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("### Detail", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithMaxLevelAndNoHeadings_RefusesRatherThanDroppingIt()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["maxLevel"] = 2 });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("headings=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithAMalformedEditsEntry_NamesTheEntryThatFailedToBind()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "notes.md",
            ["edits"] = new object?[]
            {
                new Dictionary<string, object?> { ["oldText"] = "a", ["newText"] = "b" },
                new Dictionary<string, object?> { ["oldText"] = "c", ["newText"] = 7 },
            },
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("edits[1]", text, StringComparison.Ordinal);
        Assert.Contains("falls near:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithAPartlyRefusedBatch_LeadsWithWhatLandedAndRefusesUnderneath()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["dryRun"] = true,
            ["edits"] = new object?[]
            {
                new Dictionary<string, object?> { ["path"] = "notes.md", ["oldText"] = "# Fixture notes", ["newText"] = "# Fixture notes edited" },
                new Dictionary<string, object?> { ["path"] = "tests/Fixture.Trading.Tests/DeliberateOutcomesTests.cs", ["oldText"] = "namespace", ["newText"] = "namespace" },
            },
        });

        var refused = text.IndexOf("REFUSED", StringComparison.Ordinal);

        Assert.True(refused > 0, text);
        Assert.False(text.StartsWith("ERROR", StringComparison.Ordinal), text);
        Assert.True(text.IndexOf("notes.md", StringComparison.Ordinal) < refused, text);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithAGlobArgument_NamesThePathsParameterAndAWorkedGlob()
    {
        var text = await server.CallAsync("analyze", new() { ["glob"] = "src/**/*.cs" });

        Assert.Contains("unrecognized glob", text, StringComparison.Ordinal);
        Assert.Contains("paths=[\"src/**/*.cs\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_RejectingAnArgument_CarriesAWorkedCopyPasteCall()
    {
        var text = await server.CallAsync("search_text", new() { ["globs"] = "src/**/*.cs" });

        Assert.Contains("example: search_text query=", text, StringComparison.Ordinal);
        Assert.Contains("glob=\"src/**/*.cs\"", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task EditText_WithAnOldTextThatBeginsWithANewline_LeavesEveryOtherLineEndingUntouched(string ending)
    {
        var relative = "line-ending-probe" + (ending.Length is 1 ? "-lf" : "-crlf") + ".md";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, relative);
        var before = string.Join(ending, ["# Title", string.Empty, "## Alpha", "alpha body", string.Empty, "## Bravo", "bravo body", string.Empty]);

        await File.WriteAllTextAsync(path, before, TestContext.Current.CancellationToken);

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = relative,
                ["oldText"] = "\n## Bravo",
                ["newText"] = "\n## Charlie",
            });

            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Equal(before.Replace("## Bravo", "## Charlie", StringComparison.Ordinal), after);
            Assert.Equal(ending, LineEndings.Uniform(after));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task EditText_WithAnOldTextThatEndsWithANewline_LeavesEveryOtherLineEndingUntouched(string ending)
    {
        var relative = "line-ending-tail-probe" + (ending.Length is 1 ? "-lf" : "-crlf") + ".md";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, relative);
        var before = string.Join(ending, ["# Title", string.Empty, "## Alpha", "alpha body", string.Empty, "## Bravo", "bravo body", string.Empty]);

        await File.WriteAllTextAsync(path, before, TestContext.Current.CancellationToken);

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = relative,
                ["oldText"] = "## Bravo\n",
                ["newText"] = "## Charlie\n",
            });

            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Equal(before.Replace("## Bravo", "## Charlie", StringComparison.Ordinal), after);
            Assert.Equal(ending, LineEndings.Uniform(after));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SearchText_WithContainers_NamesTheDeclarationEachHitSitsIn()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "repository.Submit",
            ["glob"] = "**/OrderService.cs",
            ["containers"] = true,
        });

        Assert.Contains("OrderService.Submit", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs:11", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithContainers_AndCountOnly_IsRefusedByName()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "Submit",
            ["glob"] = "**/OrderService.cs",
            ["containers"] = true,
            ["countOnly"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("containers=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithWord_DropsTheLongerIdentifiersThatContainTheLiteral()
    {
        var loose = await server.CallAsync("search_text", new()
        {
            ["query"] = "Count",
            ["glob"] = "**/OrderService.cs",
        });

        var whole = await server.CallAsync("search_text", new()
        {
            ["query"] = "Count",
            ["glob"] = "**/OrderService.cs",
            ["word"] = true,
        });

        Assert.Contains("PendingCount", loose, StringComparison.Ordinal);
        Assert.DoesNotContain("PendingCount", whole, StringComparison.Ordinal);
        Assert.Contains("0 matches", whole, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithWord_KeepsAStandaloneLiteral()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "Unused",
            ["glob"] = "**/OrderService.cs",
            ["word"] = true,
        });

        Assert.Contains("OrderService.cs:15", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithContainers_NamesTheDeclarationEachHitSitsIn()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["query"] = "Submit\\(order\\) &&",
            ["glob"] = "**/OrderService.cs",
            ["containers"] = true,
        });

        Assert.Contains("OrderService.SubmitTwice", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithForce_AmendsADeclarationsAttributeWithoutResendingTheDeclaration()
    {
        const string probe = "attribute-probe.cs";

        var written = await server.CallAsync("write_text", new()
        {
            ["path"] = probe,
            ["force"] = true,
            ["content"] = "namespace Fixture.Probes;\n\n[System.Obsolete(\"the first reason\")]\npublic sealed class AttributeProbe\n{\n    public int Value => 7;\n}\n",
        });

        try
        {
            Assert.DoesNotContain("ERROR", written, StringComparison.Ordinal);

            var edited = await server.CallAsync("edit_text", new()
            {
                ["path"] = probe,
                ["force"] = true,
                ["oldText"] = "the first reason",
                ["newText"] = "the second reason",
            });

            Assert.Contains("changedLines=1", edited, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new()
            {
                ["path"] = probe,
                ["startLine"] = 1,
                ["endLine"] = 7,
            });

            Assert.Contains("the second reason", read, StringComparison.Ordinal);
            Assert.DoesNotContain("the first reason", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new()
            {
                ["path"] = probe,
                ["delete"] = true,
                ["force"] = true,
            });
        }
    }

    [Fact]
    public async Task ReadText_WhenAColumnProjectionRunsOutOfCharacters_TruncatesAndNamesTheCheaperShape()
    {
        const string Probe = "terse-columns-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "| Finding | Tool |\n|---|---|\n| **A1** aaaaaaaaaaaaaaaaaaaa | read_text |\n| **A2** bbbbbbbbbbbbbbbbbbbb | read_text |\n| **A3** cccccccccccccccccccc | read_text |\n",
        });
        try
        {
            var clipped = await server.CallAsync("read_text", new() { ["path"] = Probe, ["columns"] = "Finding", ["maxChars"] = 30 });
            var whole = await server.CallAsync("read_text", new() { ["path"] = Probe, ["columns"] = "Finding" });

            Assert.Contains("1/3 rows truncated", clipped, StringComparison.Ordinal);
            Assert.Contains("next: search_regex", clipped, StringComparison.Ordinal);
            Assert.DoesNotContain("**A3**", clipped, StringComparison.Ordinal);
            Assert.Contains("**A3**", whole, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task SearchText_ScopedToCSharpFiles_SteersToTheParameterThatTurnsHitsIntoIds()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderService",
            ["glob"] = "src/**/*.cs",
        });

        Assert.Contains("containers=true names the C# declaration each hit sits in", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_ThatAlreadyAsksForContainers_DoesNotSteerToThemAgain()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "OrderService",
            ["glob"] = "src/**/*.cs",
            ["containers"] = true,
        });

        Assert.DoesNotContain("containers=true names", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_OverFilesThatCarryNoDeclaration_DoesNotSteerToContainers()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "Project",
            ["glob"] = "**/*.csproj",
        });

        Assert.DoesNotContain("containers=true names", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithContext_ReturnsThePostEditLinesAroundEachChange()
    {
        const string Path = "edit-context-probe.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Path,
            ["content"] = "alpha\nbravo\ncharlie\ndelta\necho\n",
        });

        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = Path,
            ["oldText"] = "charlie",
            ["newText"] = "charlie-two",
            ["context"] = 1,
        });

        await server.CallAsync("write_text", new() { ["path"] = Path, ["delete"] = true });

        Assert.Contains("changedLines=1", text, StringComparison.Ordinal);
        Assert.Contains("2: bravo", text, StringComparison.Ordinal);
        Assert.Contains("3: charlie-two", text, StringComparison.Ordinal);
        Assert.Contains("4: delta", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1: alpha", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithoutContext_StillAnswersInOneLine()
    {
        const string Path = "edit-nocontext-probe.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Path,
            ["content"] = "alpha\nbravo\ncharlie\n",
        });

        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = Path,
            ["oldText"] = "bravo",
            ["newText"] = "bravo-two",
        });

        await server.CallAsync("write_text", new() { ["path"] = Path, ["delete"] = true });

        Assert.Equal("edit-nocontext-probe.md  changedLines=1", text.Split('\n')[0], StringComparer.Ordinal);
        Assert.DoesNotContain("bravo-two", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(-3)]
    public async Task EditText_WithAContextOutsideItsRange_IsRefusedByNameRatherThanClamped(int context)
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "README.md",
            ["oldText"] = "TerseSharp",
            ["newText"] = "TerseSharp",
            ["context"] = context,
            ["dryRun"] = true,
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("is outside 0-10", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithCellChars_ClipsEveryProjectedCellAndCountsWhatItClipped()
    {
        var whole = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["section"] = "## Open", ["columns"] = "Finding,Proposed change" });
        var capped = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["section"] = "## Open", ["columns"] = "Finding,Proposed change", ["cellChars"] = 12 });
        var tooSmall = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["columns"] = "Finding", ["cellChars"] = 4 });
        var detached = await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["cellChars"] = 40 });

        Assert.Contains("**F1** first row | project the table down to the named columns", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("clipped", whole, StringComparison.Ordinal);

        Assert.Contains("**F1** fi... | project t...", capped, StringComparison.Ordinal);
        Assert.Contains("**F3** th... | fold an u...", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("project the table down to the named columns", capped, StringComparison.Ordinal);
        Assert.Contains("cellChars=12 clipped 6 of 6 projected cell(s)", capped, StringComparison.Ordinal);

        Assert.StartsWith("ERROR InvalidArgument", tooSmall, StringComparison.Ordinal);
        Assert.Contains("cellChars=4 is below the 8 characters a clipped cell needs", tooSmall, StringComparison.Ordinal);

        Assert.StartsWith("ERROR InvalidArgument", detached, StringComparison.Ordinal);
        Assert.Contains("no columns= was passed", detached, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IfUnchangedSince_RefusesAWriteWhoseFileMovedAndLetsOneThroughWhoseFileDidNot()
    {
        const string Probe = "terse-stale-write-probe.md";
        const string Second = "terse-stale-write-probe-two.md";
        var full = Path.Combine(TerseServerFixture.FixtureRoot, Probe);

        await server.CallAsync("write_text", new()
        {
            ["files"] = new object[]
            {
                new Dictionary<string, object> { ["path"] = Probe, ["content"] = "# Probe\n\noriginal\n" },
                new Dictionary<string, object> { ["path"] = Second, ["content"] = "# Second\n\noriginal\n" },
            },
        });
        try
        {
            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true, ["stamp"] = true });
            var stamp = Stamped(read);

            var unmoved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "original",
                ["newText"] = "rewritten",
                ["ifUnchangedSince"] = stamp,
                ["dryRun"] = true,
            });

            var spread = await server.CallAsync("edit_text", new()
            {
                ["ifUnchangedSince"] = stamp,
                ["edits"] = new object[]
                {
                    new Dictionary<string, object> { ["path"] = Probe, ["oldText"] = "original", ["newText"] = "a" },
                    new Dictionary<string, object> { ["path"] = Second, ["oldText"] = "original", ["newText"] = "b" },
                },
            });

            var zoneless = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "original",
                ["newText"] = "rewritten",
                ["ifUnchangedSince"] = stamp.TrimEnd('Z'),
            });

            File.SetLastWriteTimeUtc(full, DateTime.UtcNow.AddSeconds(5));

            var moved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "original",
                ["newText"] = "rewritten",
                ["ifUnchangedSince"] = stamp,
            });

            var restored = await server.CallAsync("write_text", new()
            {
                ["path"] = Probe,
                ["ref"] = "HEAD",
                ["ifUnchangedSince"] = stamp,
            });

            var malformed = await server.CallAsync("write_text", new()
            {
                ["path"] = Probe,
                ["content"] = "# Probe\n\nclobbered\n",
                ["ifUnchangedSince"] = "yesterday",
            });

            var moving = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["section"] = "# Probe",
                ["toPath"] = Second,
                ["ifUnchangedSince"] = stamp,
            });

            var tracked = Stamped(await server.CallAsync("read_text", new() { ["path"] = "notes.md", ["verbose"] = true, ["stamp"] = true }));

            var fresh = await server.CallAsync("write_text", new()
            {
                ["path"] = "notes.md",
                ["ref"] = "HEAD",
                ["ifUnchangedSince"] = tracked,
                ["dryRun"] = true,
            });

            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("ERROR InvalidArgument", moving, StringComparison.Ordinal);
            Assert.Contains("this call writes 2", moving, StringComparison.Ordinal);

            Assert.DoesNotContain("ERROR", fresh, StringComparison.Ordinal);

            Assert.Contains("stamp=", read, StringComparison.Ordinal);
            Assert.EndsWith("Z", stamp, StringComparison.Ordinal);

            Assert.Contains("changedLines=1", unmoved, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", unmoved, StringComparison.Ordinal);

            Assert.Contains("ERROR InvalidArgument", spread, StringComparison.Ordinal);
            Assert.Contains("ifUnchangedSince carries ONE file's stamp and this call writes 2", spread, StringComparison.Ordinal);

            Assert.Contains("ERROR InvalidArgument", zoneless, StringComparison.Ordinal);
            Assert.Contains("is not a round-trip UTC timestamp", zoneless, StringComparison.Ordinal);

            Assert.Contains("ERROR EditConflict", moved, StringComparison.Ordinal);
            Assert.Contains("so another writer changed it after you read it", moved, StringComparison.Ordinal);

            Assert.Contains("ERROR EditConflict", restored, StringComparison.Ordinal);

            Assert.Contains("ERROR InvalidArgument", malformed, StringComparison.Ordinal);
            Assert.Contains("ifUnchangedSince='yesterday' is not a round-trip UTC timestamp", malformed, StringComparison.Ordinal);

            Assert.Contains("original", after, StringComparison.Ordinal);
            Assert.DoesNotContain("rewritten", after, StringComparison.Ordinal);
            Assert.DoesNotContain("clobbered", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Second, ["delete"] = true });
        }
    }

    private static string Stamped(string response)
    {
        var marker = response.IndexOf("stamp=", StringComparison.Ordinal) + "stamp=".Length;
        var tail = response.AsSpan(marker);
        var end = tail.IndexOfAny(" \r\n");

        return new string(end < 0 ? tail : tail[..end]);
    }

    [Fact]
    public async Task ReadText_WithSeveralRanges_ReturnsOnlyThoseLinesAndNumbersOnlyTheJumps()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["ranges"] = new[] { "1", "3-4" },
        });

        var lines = text.Split('\n');

        Assert.Equal("3 lines", lines[0]);
        Assert.Equal("1: {", lines[1]);
        Assert.StartsWith("3: ", lines[2], StringComparison.Ordinal);
        Assert.Contains("MaxVolume", lines[2], StringComparison.Ordinal);
        Assert.DoesNotContain("4: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("2: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("5: ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithRangesBesideAStartLine_IsRefusedNamingBoth()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["ranges"] = new[] { "1" },
            ["startLine"] = 2,
        });

        Assert.StartsWith("ERROR ", text, StringComparison.Ordinal);
        Assert.Contains("ranges", text, StringComparison.Ordinal);
        Assert.Contains("startLine", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithAMalformedRange_IsRefusedNamingTheEntry()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["ranges"] = new[] { "7-3" },
        });

        Assert.StartsWith("ERROR ", text, StringComparison.Ordinal);
        Assert.Contains("7-3", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithEveryRangePastTheEnd_SaysSoInsteadOfAnsweringEmpty()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "appsettings.json",
            ["ranges"] = new[] { "90-99" },
        });

        Assert.Contains("past the last line", text, StringComparison.Ordinal);
        Assert.Contains("total=5", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithAnEmptyRangesArray_AnswersExactlyWhatNoRangesWouldAnswer()
    {
        var plain = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/OrderBook.cs" });
        var empty = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["ranges"] = Array.Empty<string>(),
        });

        Assert.Equal(WithoutTheOnceOffNotice(plain), WithoutTheOnceOffNotice(empty));
        Assert.DoesNotContain("namespace Fixture.Trading;", empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_Tracked_IsCaseSensitiveExactlyWhereTheFilesystemIs()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution");
        var twin = Path.Combine(root, "NOTES.md");
        var created = !File.Exists(twin);

        if (created)
            await File.WriteAllTextAsync(twin, "twin\n", TestContext.Current.CancellationToken);

        try
        {
            var tracked = await server.CallAsync("find_files", new() { ["glob"] = "*.md", ["tracked"] = true });

            Assert.Contains("notes.md", tracked, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTES.md", tracked, StringComparison.Ordinal);
        }
        finally
        {
            if (created)
                File.Delete(twin);
        }
    }

    [Fact]
    public async Task EditText_BatchGroupsPathsExactlyAsTheFilesystemDoes()
    {
        var root = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution");
        var lower = Path.Combine(root, "terse-case-probe.md");
        var upper = Path.Combine(root, "TERSE-CASE-PROBE.md");

        await File.WriteAllTextAsync(lower, "alpha\n", TestContext.Current.CancellationToken);

        var twin = !File.Exists(upper);

        if (twin)
            await File.WriteAllTextAsync(upper, "beta\n", TestContext.Current.CancellationToken);

        try
        {
            await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                new Dictionary<string, object> { ["path"] = "terse-case-probe.md", ["oldText"] = "alpha", ["newText"] = "one" },
                new Dictionary<string, object> { ["path"] = "TERSE-CASE-PROBE.md", ["oldText"] = twin ? "beta" : "one", ["newText"] = "two" },
                },
            });

            if (twin)
            {
                Assert.Equal("one\n", await File.ReadAllTextAsync(lower, TestContext.Current.CancellationToken));
                Assert.Equal("two\n", await File.ReadAllTextAsync(upper, TestContext.Current.CancellationToken));
            }
            else
            {
                Assert.Equal("two\n", await File.ReadAllTextAsync(lower, TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            File.Delete(lower);

            if (twin)
                File.Delete(upper);
        }
    }

    [Fact]
    public async Task FindFiles_ForACheckedInClaudeCommand_ListsItWhileStillHidingTheSessionState()
    {
        var text = await server.CallAsync("find_files", new()
        {
            ["globs"] = new[] { ".claude/**/*.md", ".claude/**/*.json" },
        });

        Assert.Contains("ship.md", text, StringComparison.Ordinal);
        Assert.Contains("reviewer.md", text, StringComparison.Ordinal);
        Assert.DoesNotContain("settings.json", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ghost.md", text, StringComparison.Ordinal);
        Assert.DoesNotContain("session.json", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_RestoringAFileThatAlreadyMatchesTheRef_IsAByteIdenticalNoOpAndSaysSo()
    {
        await server.CallAsync("write_text", new() { ["path"] = "appsettings.json", ["ref"] = "HEAD" });

        var restored = await server.CallAsync("write_text", new() { ["path"] = "appsettings.json", ["ref"] = "HEAD" });
        var status = await server.CallAsync("changed_files", new() { ["path"] = "appsettings.json" });

        Assert.Contains("0 files changed", restored, StringComparison.Ordinal);
        Assert.Contains("no change - the result is identical to what is already there", restored, StringComparison.Ordinal);
        Assert.DoesNotContain("changedLines=", restored, StringComparison.Ordinal);
        Assert.StartsWith("0 files", status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_ForAConcretePath_TellsAbsentApartFromExcluded()
    {
        var scratch = Path.Combine(TerseServerFixture.FixtureRoot, "node_modules", "pkg");

        Directory.CreateDirectory(scratch);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(scratch, "index.js"), "scratch", TestContext.Current.CancellationToken);

            var excluded = await server.CallAsync("find_files", new() { ["glob"] = "node_modules/pkg/index.js" });
            var absent = await server.CallAsync("find_files", new() { ["glob"] = "node_modules/pkg/missing.js" });

            Assert.Contains("EXCLUDED", excluded, StringComparison.Ordinal);
            Assert.Contains("'node_modules'", excluded, StringComparison.Ordinal);
            Assert.Contains("find_files root=\"" + scratch.Replace('\\', '/') + "\" glob=\"index.js\" stamps=true", excluded, StringComparison.Ordinal);
            Assert.Contains("ABSENT", absent, StringComparison.Ordinal);
            Assert.DoesNotContain("EXCLUDED", absent, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.Combine(TerseServerFixture.FixtureRoot, "node_modules"), recursive: true);
        }
    }

    [Fact]
    public async Task SearchText_TruncatedInsideOneFile_NamesTheTailReadInsteadOfANarrowerGlob()
    {
        var clipped = await server.CallAsync("search_text", new() { ["query"] = "Submit", ["glob"] = "src/Fixture.Trading/OrderService.cs", ["maxResults"] = 1 });
        var whole = await server.CallAsync("search_text", new() { ["query"] = "Submit", ["glob"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.Contains("truncated", clipped, StringComparison.Ordinal);
        Assert.Contains("every match is in ONE file", clipped, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs\" tail=N", clipped, StringComparison.Ordinal);
        Assert.DoesNotContain("every match is in ONE file", whole, StringComparison.Ordinal);

        var spread = await server.CallAsync("search_text", new() { ["query"] = "Submit", ["glob"] = "src/**/*.cs", ["maxResults"] = 1 });

        Assert.Contains("truncated", spread, StringComparison.Ordinal);
        Assert.DoesNotContain("every match is in ONE file", spread, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithHeadings_FoldsADeepMapToTheLevelsThatFitAndSaysWhatItHid()
    {
        const string Probe = "terse-i556-probe.md";
        var content = new StringBuilder("# Probe\n");

        for (var section = 0; section < 45; section++)
        {
            content.Append(CultureInfo.InvariantCulture, $"\n## Section {section}\n");

            for (var nested = 0; nested < 2; nested++)
                content.Append(CultureInfo.InvariantCulture, $"\n### Nested {section}-{nested}\n\nbody\n");
        }

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content.ToString() });

        try
        {
            var folded = await server.CallAsync("read_text", new() { ["path"] = Probe, ["headings"] = true });
            var whole = await server.CallAsync("read_text", new() { ["path"] = Probe, ["headings"] = true, ["verbose"] = true });

            Assert.Contains("46 sections", folded, StringComparison.Ordinal);
            Assert.Contains("maxLevel=2 applied - 90 deeper section(s) hidden", folded, StringComparison.Ordinal);
            Assert.DoesNotContain("Nested 0-0", folded, StringComparison.Ordinal);
            Assert.Contains("136 sections", whole, StringComparison.Ordinal);
            Assert.Contains("Nested 0-0", whole, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task FindFiles_ForAConcretePathOutsideTheRoot_SaysSoInsteadOfProbingIt()
    {
        var escaped = await server.CallAsync("find_files", new() { ["glob"] = "../../README.md" });

        Assert.Contains("OUTSIDE", escaped, StringComparison.Ordinal);
        Assert.DoesNotContain("EXISTS", escaped, StringComparison.Ordinal);
        Assert.DoesNotContain("ABSENT", escaped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WhenAFilterDroppedTheOnlyMatch_NamesTheFilterRatherThanGuessingACause()
    {
        var filtered = await server.CallAsync("find_files", new() { ["glob"] = "appsettings.json", ["name"] = "zzz-no-such-name" });

        Assert.Contains("EXISTS", filtered, StringComparison.Ordinal);
        Assert.Contains("the name= filter is applied after the glob", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain("symlink", filtered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_ForAFileCarryingAUtf16ByteOrderMark_ServesItInsteadOfCallingItBinary()
    {
        var directory = Directory.CreateTempSubdirectory("terse-utf16");

        try
        {
            var path = Path.Combine(directory.FullName, "TransactionsReport.cshtml");

            await File.WriteAllBytesAsync(
                path,
                [.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes("@Model.BalanceString\n")],
                TestContext.Current.CancellationToken);

            var text = await server.CallAsync("read_text", new() { ["path"] = path });

            Assert.Contains("@Model.BalanceString", text, StringComparison.Ordinal);
            Assert.DoesNotContain("looks binary", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task ReadText_ForAWholeVerboseCSharpFile_PricesTheOutlineItOptedOutOf()
    {
        var whole = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["verbose"] = true });
        var ranged = await server.CallAsync("read_text", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["startLine"] = 1, ["endLine"] = 10 });

        Assert.Contains("this read cost", whole, StringComparison.Ordinal);
        Assert.Contains("get_file_outline path=src/Fixture.Trading/WideSurface.cs", whole, StringComparison.Ordinal);
        Assert.DoesNotContain("this read cost", ranged, StringComparison.Ordinal);

        var read = Priced(whole, "this read cost ");
        var outline = Priced(whole, " costs ");

        Assert.True(
            outline < read,
            string.Create(CultureInfo.InvariantCulture, $"the outline is priced at {outline} tokens against {read} for the whole read"));
    }

    private static int Priced(string text, string marker)
    {
        var at = text.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = at;

        while (end < text.Length && char.IsDigit(text[end]))
            end++;

        return int.Parse(text.AsSpan(at, end - at), CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task ReadText_ForAUtf16FileWithNoByteOrderMark_DecodesItInsteadOfRefusingItAsBinary()
    {
        var path = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "FixtureSolution", "terse-utf16-probe.txt");

        await File.WriteAllBytesAsync(path, Encoding.Unicode.GetBytes("alpha\r\nbeta\r\n"), TestContext.Current.CancellationToken);
        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = "terse-utf16-probe.txt" });

            Assert.Contains("alpha", text, StringComparison.Ordinal);
            Assert.Contains("beta", text, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC decoded as utf-16", text, StringComparison.Ordinal);
            Assert.DoesNotContain("looks binary", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task WriteText_WhenTheCompileGateRollsItBack_HoldsTheContentSoTheRetryIsATokenAndAUsing()
    {
        const string Probe = "src/Fixture.Trading/RetryProbe.cs";
        const string Seed = "namespace Fixture.Trading;\n\npublic sealed class RetryProbe\n{\n    public int Values => 0;\n}\n";
        const string Content = "namespace Fixture.Trading;\n\npublic sealed class RetryProbe\n{\n    public ImmutableArray<int> Values => [];\n}\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Seed, ["force"] = true });
        try
        {
            var rejected = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Content, ["force"] = true });

            Assert.Contains("CompileRegression", rejected, StringComparison.Ordinal);
            Assert.Contains("retryWith=", rejected, StringComparison.Ordinal);

            var tail = rejected[(rejected.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..];
            var applied = await server.CallAsync("write_text", new()
            {
                ["retryWith"] = tail.Split('\n')[0].Trim(),
                ["usings"] = new[] { "System.Collections.Immutable" },
                ["force"] = true,
            });

            Assert.False(applied.Contains("ERROR", StringComparison.Ordinal), applied);
            Assert.Contains("RetryProbe.cs", applied, StringComparison.Ordinal);

            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("using System.Collections.Immutable;", after, StringComparison.Ordinal);
            Assert.Contains("ImmutableArray<int>", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ADryRunOfANewFileWithAnUnresolvedName_SaysTheEditWouldLandAndWritesNothing()
    {
        const string Probe = "src/Fixture.Trading/UnresolvedDryRunProbe.cs";
        const string Content = "namespace Fixture.Trading;\n\npublic sealed class UnresolvedDryRunProbe\n{\n    public NoSuchTypeAnywhere? Value { get; }\n}\n";

        var preview = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Content, ["force"] = true, ["dryRun"] = true });
        var listing = await server.CallAsync("find_files", new() { ["glob"] = Probe });

        Assert.Contains("UNRESOLVED 1 name(s)", preview, StringComparison.Ordinal);
        Assert.Contains("the edit would be applied, not rolled back", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("the edit was applied", preview, StringComparison.Ordinal);
        Assert.Contains("ABSENT", listing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_ANewFileWhoseOnlyErrorIsAnUnresolvedName_LandsAndSaysItWasNotRolledBack()
    {
        const string Probe = "src/Fixture.Trading/UnresolvedLandsProbe.cs";
        const string Content = "namespace Fixture.Trading;\n\npublic sealed class UnresolvedLandsProbe\n{\n    public NoSuchTypeAnywhere? Value { get; }\n}\n";

        try
        {
            var applied = await server.WriteNewAsync(new() { ["path"] = Probe, ["content"] = Content, ["force"] = true });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("CS0246", applied, StringComparison.Ordinal);
            Assert.Contains("the edit was applied, not rolled back", applied, StringComparison.Ordinal);
            Assert.Contains("NoSuchTypeAnywhere", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ANewFileWithAnErrorThatIsNotAnUnresolvedName_IsRolledBackAndNeverWritten()
    {
        const string Probe = "src/Fixture.Trading/UndefinedCallProbe.cs";
        const string Content = "namespace Fixture.Trading;\n\npublic sealed class UndefinedCallProbe\n{\n    public int Value => noSuchHelperAnywhere(1);\n}\n";

        try
        {
            var rejected = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Content, ["force"] = true });
            var listing = await server.CallAsync("find_files", new() { ["glob"] = Probe });

            Assert.Contains("CompileRegression", rejected, StringComparison.Ordinal);
            Assert.Contains("CS0103", rejected, StringComparison.Ordinal);
            Assert.Contains("ABSENT", listing, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_Description_SaysANewFileWithAnUnresolvedNameLandsInsteadOfRollingBack()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var description = tools.Single(tool => tool.Name == "write_text").Description;

        Assert.Contains("UNRESOLVED", description, StringComparison.Ordinal);
        Assert.Contains("CS0246", description, StringComparison.Ordinal);
    }

    private static string WithoutTheOnceOffNotice(string text) => string.Join(
        '\n',
        text.Split('\n').Where(line => !line.StartsWith("compilations=realized", StringComparison.Ordinal)));

    [Fact]
    public async Task WriteText_RetriedWithACorrectedContent_WritesThatContentInsteadOfReplayingTheHeldOne()
    {
        const string Probe = "src/Fixture.Trading/RetryContentProbe.cs";
        const string Seed = "namespace Fixture.Trading;\n\npublic sealed class RetryContentProbe\n{\n    public int Values => 0;\n}\n";
        const string Rejected = "namespace Fixture.Trading;\n\npublic sealed class RetryContentProbe\n{\n    public HeldTypeThatDoesNotExist Values => null!;\n}\n";
        const string Corrected = "namespace Fixture.Trading;\n\npublic sealed class RetryContentProbe\n{\n    public int Values => 41;\n}\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Seed, ["force"] = true });
        try
        {
            var rejected = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Rejected, ["force"] = true });
            var tail = rejected[(rejected.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..];
            var applied = await server.CallAsync("write_text", new() { ["retryWith"] = tail.Split('\n')[0].Trim(), ["content"] = Corrected, ["force"] = true });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("CompileRegression", rejected, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("Values => 41", after, StringComparison.Ordinal);
            Assert.DoesNotContain("HeldTypeThatDoesNotExist", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_OverwritingACSharpFileWithoutSomeOfItsMembers_NamesEveryDeclarationItDrops()
    {
        const string Truncated = """
            namespace Fixture.Trading;

            public sealed class OrderService
            {
                private readonly IOrderRepository repository;

                public OrderService(IOrderRepository repository) => this.repository = repository;

                public int PendingCount => repository.PendingCount;

                public bool Submit(Order order) => repository.Submit(order);

                public bool SubmitTwice(Order order) => Submit(order) && Submit(order);
            }
            """;

        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["content"] = Truncated,
            ["force"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("WARNING this overwrite drops 2 declaration(s) the file on disk held just before this write: OrderService.Unused(), OrderService.NeverCalled()", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_GivingAMethodATrailingOptionalParameter_ReportsNoDroppedDeclaration()
    {
        const string Resigned = """
            namespace Fixture.Trading;

            public sealed class OrderService
            {
                private readonly IOrderRepository repository;

                public OrderService(IOrderRepository repository) => this.repository = repository;

                public int PendingCount => repository.PendingCount;

                public bool Submit(Order order) => repository.Submit(order);

                public bool SubmitTwice(Order order) => Submit(order) && Submit(order);

                public int Unused(int seed = 0) => 7 + seed;

                private int NeverCalled() => 42;
            }
            """;

        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["content"] = Resigned,
            ["force"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("+    public int Unused(int seed = 0) => 7 + seed;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("drops", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_RestoringACSharpFileFromARef_DoesNotWarnAboutTheDeclarationsTheRestoreRemoves()
    {
        const string Target = "src/Fixture.Trading/OrderService.cs";
        var full = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");
        var stamp = File.GetLastWriteTimeUtc(full);
        var original = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

        try
        {
            var added = await server.CallAsync("write_text", new()
            {
                ["path"] = Target,
                ["content"] = original.Replace("    private int NeverCalled() => 42;", "    private int NeverCalled() => 42;\n\n    public int Added() => 1;", StringComparison.Ordinal),
                ["force"] = true,
            });

            var restored = await server.CallAsync("write_text", new() { ["path"] = Target, ["ref"] = "HEAD" });

            Assert.DoesNotContain("ERROR", added, StringComparison.Ordinal);
            Assert.Contains("changedLines=", restored, StringComparison.Ordinal);
            Assert.DoesNotContain("drops", restored, StringComparison.Ordinal);
            Assert.DoesNotContain("Added()", await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Target, ["ref"] = "HEAD" });
            File.SetLastWriteTimeUtc(full, stamp);
        }
    }

    [Fact]
    public async Task ReadText_OnAFileAnotherProcessHoldsOpenForWriting_ReadsItInsteadOfRefusing()
    {
        const string Relative = "terse-held-open-probe.log";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, Relative);
        await File.WriteAllTextAsync(path, "first line\nHELD-OPEN-MARKER\n", TestContext.Current.CancellationToken);

        try
        {
            await using (new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                var whole = await server.CallAsync("read_text", new() { ["path"] = Relative });
                var tailed = await server.CallAsync("read_text", new() { ["path"] = Relative, ["tail"] = 1 });

                Assert.DoesNotContain("ERROR", whole, StringComparison.Ordinal);
                Assert.Contains("HELD-OPEN-MARKER", whole, StringComparison.Ordinal);
                Assert.Contains("HELD-OPEN-MARKER", tailed, StringComparison.Ordinal);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadText_OnAFileHeldWithNoReadSharing_AnswersFileLockedInsteadOfAnArgumentError()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows makes FileShare.None a mandatory lock, so only there can a held handle stop a read");
        const string Relative = "terse-locked-probe.log";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, Relative);
        await File.WriteAllTextAsync(path, "LOCKED\n", TestContext.Current.CancellationToken);

        try
        {
            await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var text = await server.CallAsync("read_text", new() { ["path"] = Relative });

                Assert.Contains("ERROR FileLocked", text, StringComparison.Ordinal);
                Assert.Contains("find_files stamps=true", text, StringComparison.Ordinal);
                Assert.DoesNotContain("InvalidArgument", text, StringComparison.Ordinal);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SearchRegex_WithPaths_SearchesTheUnionOfEveryGlobInOnePass()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["query"] = "\\S",
            ["paths"] = new[] { "**/*.csproj", "src/**/OrderBook.cs" },
            ["countOnly"] = true,
            ["maxResults"] = 500,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("OrderBook.cs", text, StringComparison.Ordinal);
        Assert.Contains(".csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithPathsAndRoot_SearchesTheUnionOfThoseGlobsUnderThatDirectory()
    {
        var directory = Directory.CreateTempSubdirectory("terse-search-paths-");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "alpha.cs"), "PATHS-MARKER", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "beta.md"), "PATHS-MARKER", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "gamma.txt"), "PATHS-MARKER", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("search_text", new()
            {
                ["query"] = "PATHS-MARKER",
                ["root"] = directory.FullName,
                ["paths"] = new[] { "*.cs", "*.md" },
            });

            Assert.Contains("alpha.cs", text, StringComparison.Ordinal);
            Assert.Contains("beta.md", text, StringComparison.Ordinal);
            Assert.DoesNotContain("gamma.txt", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task SearchText_WithABlankPathsEntry_RefusesItByName()
    {
        var text = await server.CallAsync("search_text", new() { ["query"] = "x", ["paths"] = new[] { "src/**/*.cs", "" } });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("paths", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithLinesAsOneRange_ReadsExactlyWhatStartLineAndEndLineRead()
    {
        var aliased = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["lines"] = "2-3" });
        var paired = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["startLine"] = 2, ["endLine"] = 3 });

        Assert.StartsWith("2 lines", aliased, StringComparison.Ordinal);
        Assert.Equal(paired, aliased);
    }

    [Fact]
    public async Task ReadText_WithLinesNamingOneLine_ReadsThatLineOnly()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["lines"] = "2" });
        var lines = text.Split('\n');

        Assert.StartsWith("2: ", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain("3: ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("startLine")]
    [InlineData("endLine")]
    [InlineData("tail")]
    public async Task ReadText_WithLinesBesideAnotherRangeForm_RefusesNamingLines(string other)
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["lines"] = "2-3", [other] = 5 });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'lines' already names the range", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithLinesBesideRanges_RefusesNamingLines()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["lines"] = "2-3", ["ranges"] = new[] { "1" } });

        Assert.Contains("'lines' already names the range", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithAMalformedLinesValue_RefusesItByName()
    {
        var text = await server.CallAsync("read_text", new() { ["path"] = "appsettings.json", ["lines"] = "40-2" });

        Assert.Contains("'lines' value '40-2' is not a line or a line range", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_OverAnExistingFileItKeepsAlmostNothingOf_IsRefusedUnlessOverwriteIsPassed()
    {
        const string Probe = "terse-overwrite-probe.md";
        const string Original = "# Plan\n\nalpha step\nbeta step\ngamma step\ndelta step\n";
        const string Unrelated = "# Plan\n\nsomething else entirely\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Original });
        try
        {
            var refused = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Unrelated });
            var kept = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });
            var forced = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Unrelated, ["force"] = true });
            var replaced = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Unrelated, ["overwrite"] = true });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Contains("terse-overwrite-probe.md already exists and this write keeps 1 of its 5 content lines", refused, StringComparison.Ordinal);
            Assert.Contains("overwrite=true", refused, StringComparison.Ordinal);
            Assert.Contains("alpha step", kept, StringComparison.Ordinal);
            Assert.StartsWith("ERROR InvalidArgument", forced, StringComparison.Ordinal);
            Assert.StartsWith("overwrote existing  terse-overwrite-probe.md  changedLines=", replaced, StringComparison.Ordinal);
            Assert.Contains("something else entirely", after, StringComparison.Ordinal);
            Assert.DoesNotContain("alpha step", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ReplacingAnExistingFile_SaysSoInItsOneLineAndCreatingOneDoesNot()
    {
        const string Probe = "terse-overwrite-marker-probe.md";

        try
        {
            var created = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Notes\n\nfirst line\nsecond line\n" });
            var replaced = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Notes\n\nfirst line\nsecond line changed\n" });

            Assert.StartsWith("terse-overwrite-marker-probe.md  changedLines=", created, StringComparison.Ordinal);
            Assert.StartsWith("overwrote existing  terse-overwrite-marker-probe.md  changedLines=1", replaced, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ForcingACSharpFileOverAnUnrelatedOne_IsStillRefusedWithoutOverwrite()
    {
        const string Unrelated = "namespace Fixture.Trading;\n\npublic sealed class SomethingElse\n{\n    public int Value => 1;\n}\n";

        var refused = await server.CallAsync("write_text", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["content"] = Unrelated, ["force"] = true, ["dryRun"] = true });
        var previewed = await server.CallAsync("write_text", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["content"] = Unrelated, ["force"] = true, ["overwrite"] = true, ["dryRun"] = true });

        Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
        Assert.Contains("overwrite=true", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("already exists and this write keeps", previewed, StringComparison.Ordinal);
        Assert.Contains("SomethingElse", previewed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_AFilesBatchOverAnUnrelatedExistingFile_IsRefusedUnlessOverwriteIsPassed()
    {
        const string Probe = "terse-overwrite-batch-probe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Plan\n\nalpha step\nbeta step\ngamma step\ndelta step\n" });
        try
        {
            var entry = new Dictionary<string, object> { ["path"] = Probe, ["content"] = "# Plan\n\nsomething else entirely\n" };
            var refused = await server.CallAsync("write_text", new() { ["files"] = new object[] { entry } });
            var replaced = await server.CallAsync("write_text", new() { ["files"] = new object[] { entry }, ["overwrite"] = true });

            Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Contains("overwrite=true", refused, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", replaced, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_AFilesBatchRefusedForOverwritingAnUnrelatedFile_HoldsTheBatchSoTheRetryIsATokenAndOverwrite()
    {
        const string Kept = "terse-overwrite-token-kept.md";
        const string Replaced = "terse-overwrite-token-replaced.md";

        await server.CallAsync("write_text", new() { ["path"] = Replaced, ["content"] = "# Plan\n\nalpha step\nbeta step\ngamma step\ndelta step\n" });
        try
        {
            var files = new object[]
            {
                new Dictionary<string, object> { ["path"] = Kept, ["content"] = "# Kept\n\nfresh file\n" },
                new Dictionary<string, object> { ["path"] = Replaced, ["content"] = "# Plan\n\nsomething else entirely\n" },
            };
            var refused = await server.CallAsync("write_text", new() { ["files"] = files });
            var token = refused[(refused.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..].Trim();
            var replayed = await server.CallAsync("write_text", new() { ["retryWith"] = token, ["overwrite"] = true });
            var written = await server.CallAsync("read_text", new() { ["path"] = Replaced });

            Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Matches("^r[0-9]+$", token);
            Assert.DoesNotContain("ERROR", replayed, StringComparison.Ordinal);
            Assert.Contains("something else entirely", written, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Replaced, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Kept, ["delete"] = true });
        }
    }

    [Fact]
    public async Task SearchText_WithGlobAndADifferentPath_IsRefusedNamingBothInsteadOfDroppingThePath()
    {
        var text = await server.CallAsync("search_text", new()
        {
            ["query"] = "PendingCount",
            ["path"] = "src",
            ["glob"] = "**/*.cs",
            ["countOnly"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'glob' and 'path' name the same parameter", text, StringComparison.Ordinal);
        Assert.Contains("glob=\"src/**/*.cs\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DeliberateOutcomesTests.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_FollowingTheComposedGlobRemedy_CountsOnlyTheFilesUnderThatDirectory()
    {
        var text = (await server.CallAsync("search_text", new()
        {
            ["query"] = "PendingCount",
            ["glob"] = "src/**/*.cs",
            ["countOnly"] = true,
        })).Replace('\\', '/');

        Assert.Contains("src/Fixture.Trading/OrderService.cs", text, StringComparison.Ordinal);
        Assert.Contains("src/Fixture.Trading/IOrderRepository.cs", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DeliberateOutcomesTests.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithQueryAndADifferentPattern_IsRefusedOfferingQueriesInsteadOfDroppingOne()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["query"] = "PendingCount",
            ["pattern"] = "TotalVolume",
            ["glob"] = "*.cs",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'query' and 'pattern' name the same parameter", text, StringComparison.Ordinal);
        Assert.Contains("queries=[\"PendingCount\", \"TotalVolume\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WithTwoSpellingsOfGlob_RefusesDifferentValuesAndAcceptsTheSameOne()
    {
        var conflicting = await server.CallAsync("find_files", new()
        {
            ["pattern"] = "*.cs",
            ["path"] = "tests",
        });

        var agreeing = (await server.CallAsync("find_files", new()
        {
            ["glob"] = "src/**/*.cs",
            ["path"] = "src/**/*.cs",
        })).Replace('\\', '/');

        Assert.Contains("'pattern' and 'path' name the same parameter", conflicting, StringComparison.Ordinal);
        Assert.Contains("glob=\"tests/**/*.cs\"", conflicting, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", agreeing, StringComparison.Ordinal);
        Assert.Contains("src/Fixture.Trading/OrderService.cs", agreeing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithForceOnACompiledFile_RollsBackAnEditThatIntroducesACompileError()
    {
        const string Probe = "src/Fixture.Trading/GateProbe.cs";

        var written = await server.WriteNewAsync(new()
        {
            ["path"] = Probe,
            ["force"] = true,
            ["content"] = "namespace Fixture.Trading;\n\npublic sealed class GateProbe\n{\n    public int Value => Seed();\n\n    private static int Seed() => 7;\n}\n",
        });

        try
        {
            Assert.DoesNotContain("ERROR", written, StringComparison.Ordinal);

            var previewed = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["force"] = true, ["dryRun"] = true, ["oldText"] = "=> Seed();", ["newText"] = "=> Missing();" });

            Assert.Contains("errors=", previewed, StringComparison.Ordinal);
            Assert.Contains("CS0103", previewed, StringComparison.Ordinal);

            var refused = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["force"] = true, ["oldText"] = "=> Seed();", ["newText"] = "=> Missing();" });

            Assert.Contains("CompileRegression", refused, StringComparison.Ordinal);
            Assert.Contains("CS0103", refused, StringComparison.Ordinal);
            Assert.Contains("=> Seed();", await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true }), StringComparison.Ordinal);

            var gated = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["force"] = true, ["oldText"] = "=> 7;", ["newText"] = "=> 8;" });

            Assert.DoesNotContain("ERROR", gated, StringComparison.Ordinal);
            Assert.Contains("GateProbe.cs  changedLines=1", gated, StringComparison.Ordinal);

            var raw = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["force"] = true, ["allowErrors"] = true, ["oldText"] = "=> Seed();", ["newText"] = "=> Missing();" });

            Assert.DoesNotContain("ERROR", raw, StringComparison.Ordinal);
            Assert.Contains("=> Missing();", await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true }), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithABatchAcrossTwoCompiledFiles_GatesItAsOneChange()
    {
        const string SeedFile = "src/Fixture.Trading/GateProbeSeed.cs";
        const string CallerFile = "src/Fixture.Trading/GateProbeCaller.cs";
        const string NotesFile = "gate-probe-notes.md";

        Assert.DoesNotContain("ERROR", await server.WriteNewAsync(new()
        {
            ["force"] = true,
            ["files"] = new object[]
            {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SeedFile, ["content"] = "namespace Fixture.Trading;\n\npublic static class GateProbeSeed\n{\n    public static int Seed() => 7;\n}\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = CallerFile, ["content"] = "namespace Fixture.Trading;\n\npublic static class GateProbeCaller\n{\n    public static int Value() => GateProbeSeed.Seed();\n}\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = NotesFile, ["content"] = "# Notes\n\nmarker\n" },
            },
        }), StringComparison.Ordinal);

        try
        {
            var alone = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = NotesFile, ["oldText"] = "marker", ["newText"] = "MARKER" },
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SeedFile, ["oldText"] = "int Seed()", ["newText"] = "int Sow()", ["force"] = true },
                },
            });

            Assert.Contains("CompileRegression", alone, StringComparison.Ordinal);
            Assert.Contains("marker", await server.CallAsync("read_text", new() { ["path"] = NotesFile, ["verbose"] = true }), StringComparison.Ordinal);

            var together = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SeedFile, ["oldText"] = "int Seed()", ["newText"] = "int Sow()", ["force"] = true },
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = CallerFile, ["oldText"] = "GateProbeSeed.Seed()", ["newText"] = "GateProbeSeed.Sow()", ["force"] = true },
                },
            });

            Assert.DoesNotContain("ERROR", together, StringComparison.Ordinal);
            Assert.Contains("GateProbeSeed.cs  changedLines=1", together, StringComparison.Ordinal);
            Assert.Contains("GateProbeCaller.cs  changedLines=1", together, StringComparison.Ordinal);
            Assert.Contains("GateProbeSeed.Sow()", await server.CallAsync("read_text", new() { ["path"] = CallerFile, ["verbose"] = true }), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = CallerFile, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = SeedFile, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = NotesFile, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAGatedBatchWhereAnAnchorMisses_NamesTheFileAndItsTallyAboveEachFailure()
    {
        const string FirstFile = "src/Fixture.Trading/GateTallyFirst.cs";
        const string SecondFile = "src/Fixture.Trading/GateTallySecond.cs";

        Assert.DoesNotContain("ERROR", await server.WriteNewAsync(new()
        {
            ["force"] = true,
            ["files"] = new object[]
            {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = FirstFile, ["content"] = "namespace Fixture.Trading;\n\npublic static class GateTallyFirst\n{\n    public static int One() => 1;\n}\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SecondFile, ["content"] = "namespace Fixture.Trading;\n\npublic static class GateTallySecond\n{\n    public static int Two() => 2;\n}\n" },
            },
        }), StringComparison.Ordinal);

        try
        {
            var text = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = FirstFile, ["oldText"] = "=> 1;", ["newText"] = "=> 10;", ["force"] = true },
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = FirstFile, ["oldText"] = "no-such-anchor-first", ["newText"] = "x", ["force"] = true },
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SecondFile, ["oldText"] = "=> 2;", ["newText"] = "=> 20;", ["force"] = true },
                    new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = SecondFile, ["oldText"] = "no-such-anchor-second", ["newText"] = "x", ["force"] = true },
                },
            });

            var first = text.IndexOf("GateTallyFirst.cs  edits=1/2", StringComparison.Ordinal);
            var second = text.IndexOf("GateTallySecond.cs  edits=1/2", StringComparison.Ordinal);

            Assert.InRange(first, 0, text.Length);
            Assert.InRange(second, first + 1, text.Length);
            Assert.InRange(text.IndexOf("FAILED edit 2", first, StringComparison.Ordinal), first + 1, second - 1);
            Assert.InRange(text.IndexOf("FAILED edit 2", second, StringComparison.Ordinal), second + 1, text.Length);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = SecondFile, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = FirstFile, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task FindFiles_WithExclude_DropsTheFilesTheGlobCannotLeaveOut()
    {
        var all = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs" });
        var kept = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["exclude"] = "**/OrderRouter.cs" });
        var batched = await server.CallAsync("find_files", new() { ["globs"] = new[] { "**/*.cs", "*.slnx" }, ["exclude"] = "**/OrderRouter.cs" });

        Assert.Contains("OrderRouter.cs", all, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", kept, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderRouter.cs", kept, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", batched, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderRouter.cs", batched, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_ADryRunOfABatchThatWouldLand_HoldsItSoTheTokenAppliesThePreview()
    {
        const string First = "terse-preview-first.md";
        const string Second = "terse-preview-second.md";

        try
        {
            var preview = await server.CallAsync("write_text", new()
            {
                ["files"] = new List<Dictionary<string, object?>>
                {
                    new() { ["path"] = First, ["content"] = "first preview\n" },
                    new() { ["path"] = Second, ["content"] = "second preview\n" },
                },
                ["dryRun"] = true,
            });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);
            Assert.EndsWith(" applies this preview", last, StringComparison.Ordinal);
            Assert.Contains("ERROR", await server.CallAsync("read_text", new() { ["path"] = First }), StringComparison.Ordinal);

            var applied = await server.CallAsync("write_text", new() { ["retryWith"] = last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)] });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("first preview", await server.CallAsync("read_text", new() { ["path"] = First }), StringComparison.Ordinal);
            Assert.Contains("second preview", await server.CallAsync("read_text", new() { ["path"] = Second }), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = First, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Second, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ADryRunOfOneFileThatWouldLand_HoldsItSoTheTokenAppliesThePreview()
    {
        const string Notes = "terse-preview-single.md";

        try
        {
            var preview = await server.CallAsync("write_text", new() { ["path"] = Notes, ["content"] = "single preview\n", ["dryRun"] = true });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.EndsWith(" applies this preview", last, StringComparison.Ordinal);

            var applied = await server.CallAsync("write_text", new() { ["retryWith"] = last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)] });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("single preview", await server.CallAsync("read_text", new() { ["path"] = Notes }), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Notes, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayWithTheNamedImportLands()
    {
        const string Probe = "src/Fixture.Trading/PreviewRollbackProbe.cs";
        var full = Path.Combine(TerseServerFixture.FixtureRoot, Probe);

        try
        {
            var preview = await server.CallAsync("write_text", new()
            {
                ["path"] = Probe,
                ["content"] = "namespace Fixture.Trading;\n\npublic sealed class PreviewRollbackProbe\n{\n    public int Value => Encoding.UTF8.GetByteCount(\"one\");\n}\n",
                ["force"] = true,
                ["dryRun"] = true,
            });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.Contains("force=true and the retryWith token below", preview, StringComparison.Ordinal);
            Assert.Contains("would be rolled back as issued", preview, StringComparison.Ordinal);
            Assert.Matches(@"^retryWith=r\d+$", last);
            Assert.False(File.Exists(full));

            var applied = await server.CallAsync("write_text", new() { ["retryWith"] = last["retryWith=".Length..], ["usings"] = new[] { "System.Text" } });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.StartsWith("using System.Text;", await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task EditText_RolledBackOnAMissingImport_HoldsTheEditSoTheRetryIsATokenAndAUsing()
    {
        const string Probe = "src/Fixture.Trading/EditRetryProbe.cs";
        const string Seed = "namespace Fixture.Trading;\n\npublic sealed class EditRetryProbe\n{\n    public int Values => 0;\n}\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Seed, ["force"] = true });
        try
        {
            var rejected = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "public int Values => 0;",
                ["newText"] = "public ImmutableArray<int> Values => [];",
                ["force"] = true,
            });
            var last = rejected.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.Contains("ERROR CompileRegression", rejected, StringComparison.Ordinal);
            Assert.Contains("retry with usings=[\"System.Collections.Immutable\"] and the retryWith token below", rejected, StringComparison.Ordinal);
            Assert.DoesNotContain("declares no usings=", rejected, StringComparison.Ordinal);
            Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);

            var applied = await server.CallAsync("edit_text", new()
            {
                ["retryWith"] = last["retryWith=".Length..],
                ["usings"] = new[] { "System.Collections.Immutable" },
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.False(applied.Contains("ERROR", StringComparison.Ordinal), applied);
            Assert.Contains("using System.Collections.Immutable;", after, StringComparison.Ordinal);
            Assert.Contains("public ImmutableArray<int> Values => [];", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task EditText_AnAnchorMiss_HoldsNoRetryToken()
    {
        var missed = await server.CallAsync("edit_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["oldText"] = "AnAnchorThisFixtureNeverHolds",
            ["newText"] = "Anything",
            ["force"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", missed, StringComparison.Ordinal);
        Assert.DoesNotContain("retryWith=", missed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithoutForceOnACompiledFile_LandsThroughTheCompileGate()
    {
        const string Probe = "src/Fixture.Trading/UnforcedEditProbe.cs";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class UnforcedEditProbe\n{\n    public int Value => 0;\n}\n", ["force"] = true });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "public int Value => 0;",
                ["newText"] = "public int Value => 1;",
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("public int Value => 1;", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_RetryWithAOneFileTokenAndAStaleIfUnchangedSince_IsRefused()
    {
        const string Notes = "terse-stale-preview.md";
        var full = Path.Combine(TerseServerFixture.FixtureRoot, Notes);

        try
        {
            await server.CallAsync("write_text", new() { ["path"] = Notes, ["content"] = "v1\n" });
            var read = await server.CallAsync("read_text", new() { ["path"] = Notes, ["stamp"] = true });
            var stamp = read[(read.LastIndexOf("stamp=", StringComparison.Ordinal) + "stamp=".Length)..].Trim();
            var preview = await server.CallAsync("write_text", new() { ["path"] = Notes, ["content"] = "v2\n", ["dryRun"] = true, ["overwrite"] = true });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');
            var token = last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)];

            await File.WriteAllTextAsync(full, "v3\n", TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(full, DateTime.UtcNow.AddMinutes(1));

            var replayed = await server.CallAsync("write_text", new() { ["retryWith"] = token, ["ifUnchangedSince"] = stamp, ["overwrite"] = true });

            Assert.Contains("ERROR", replayed, StringComparison.Ordinal);
            Assert.Equal("v3\n", await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Notes, ["delete"] = true });
        }
    }

    [Theory]
    [InlineData("", "one\ntwo", "one\nthree\n", "one\nthree", "NOTE final newline removed")]
    [InlineData("", "one\ntwo\n", "one\nthree", "one\nthree\n", "NOTE final newline added")]
    [InlineData("insert_final_newline = true\n", "one", "two", "two\n", "insert_final_newline=true")]
    [InlineData("insert_final_newline = false\n", "one\n", "two\n", "two", "insert_final_newline=false")]
    [InlineData("", "one\n", "two\n", "two\n", null)]
    [InlineData("", "one\r\n", "two", "two\r\n", "NOTE final newline added")]
    public async Task WriteText_OverAnExistingFile_KeepsItsFinalNewlineUnlessTheEditorconfigSaysOtherwiseAndSaysWhenItChangedTheContent(
        string editorconfig,
        string existing,
        string content,
        string expected,
        string? note)
    {
        var scratch = Path.Combine(TerseServerFixture.FixtureRoot, "scratch-final-newline");

        Directory.CreateDirectory(scratch);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(scratch, ".editorconfig"), "root = true\n\n[*]\n" + editorconfig, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(scratch, "probe.txt"), existing, TestContext.Current.CancellationToken);

            var text = await server.CallAsync("write_text", new() { ["path"] = "scratch-final-newline/probe.txt", ["content"] = content, ["overwrite"] = true });
            var written = await File.ReadAllTextAsync(Path.Combine(scratch, "probe.txt"), TestContext.Current.CancellationToken);

            Assert.Equal(expected, written);
            Assert.Equal(note is not null, text.Contains("NOTE final newline", StringComparison.Ordinal));

            if (note is not null)
                Assert.Contains(note, text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Theory]
    [InlineData(true, new byte[] { 0xEF, 0xBB, 0xBF, (byte)'b', (byte)'\n' }, false)]
    [InlineData(false, new byte[] { 0xEF, 0xBB, 0xBF, (byte)'b', (byte)'\n' }, true)]
    public async Task WriteText_WithContentOpeningWithAByteOrderMark_WritesExactlyOneAndSaysWhenItAddedOne(bool existingBom, byte[] expected, bool noted)
    {
        var scratch = Path.Combine(TerseServerFixture.FixtureRoot, "scratch-byte-order-mark");

        Directory.CreateDirectory(scratch);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(scratch, ".editorconfig"), "root = true\n", TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(scratch, "probe.txt"), existingBom ? [0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n'] : [(byte)'a', (byte)'\n'], TestContext.Current.CancellationToken);

            var text = await server.CallAsync("write_text", new() { ["path"] = "scratch-byte-order-mark/probe.txt", ["content"] = "﻿b\n", ["overwrite"] = true });
            var written = await File.ReadAllBytesAsync(Path.Combine(scratch, "probe.txt"), TestContext.Current.CancellationToken);

            Assert.Equal(expected, written);
            Assert.Equal(noted, text.Contains("NOTE byte order mark added", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Fact]
    public async Task WriteText_AFilesBatchOverAFileWithNoFinalNewline_KeepsItAndNamesTheFileInTheNote()
    {
        var scratch = Path.Combine(TerseServerFixture.FixtureRoot, "scratch-final-newline-batch");

        Directory.CreateDirectory(scratch);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(scratch, ".editorconfig"), "root = true\n", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(scratch, "probe.txt"), "one\ntwo", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("write_text", new()
            {
                ["files"] = new object[] { new Dictionary<string, object?> { ["path"] = "scratch-final-newline-batch/probe.txt", ["content"] = "one\nthree\n" } },
                ["overwrite"] = true,
            });

            Assert.Equal("one\nthree", await File.ReadAllTextAsync(Path.Combine(scratch, "probe.txt"), TestContext.Current.CancellationToken));
            Assert.Contains("scratch-final-newline-batch/probe.txt  NOTE final newline removed", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    [Fact]
    public async Task ReadText_WithRangesSentAsObjects_AnswersARemedyCarryingTheWorkedRangesExample()
    {
        using var ranges = System.Text.Json.JsonDocument.Parse("""[{"path":"src/Fixture.Trading/OrderService.cs","startLine":1,"endLine":2}]""");

        var text = await server.CallAsync("read_text", new()
        {
            ["paths"] = new[] { "src/Fixture.Trading/OrderService.cs" },
            ["ranges"] = ranges.RootElement,
        });

        Assert.Contains("InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("example: read_text path=\"src/App/Order.cs\" ranges=[\"42\",\"101-102\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WhosePayloadWritesAnInvisibleCharacter_SaysWhereAndAnEscapeLandsVerbatim()
    {
        const string Probe = "src/Fixture.Trading/InvisiblePayloadProbe.cs";
        var escape = (char)92 + "uFEFF";
        var mark = ((char)0xFEFF).ToString();
        var empty = "public string Value => \"\";";
        var escaped = "public string Value => \"" + escape + "\";";
        var marked = "public string Value => \"" + mark + "\";";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class InvisiblePayloadProbe\n{\n    " + empty + "\n}\n", ["force"] = true });
        try
        {
            var plain = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = empty, ["newText"] = escaped });
            var verbatim = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });
            var invisible = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = escaped, ["newText"] = marked });

            Assert.DoesNotContain("ERROR", plain, StringComparison.Ordinal);
            Assert.DoesNotContain("NOTE invisible", plain, StringComparison.Ordinal);
            Assert.Contains(escaped, verbatim, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", invisible, StringComparison.Ordinal);
            Assert.Contains("NOTE invisible U+FEFF written at ", invisible, StringComparison.Ordinal);
            Assert.Contains("InvisiblePayloadProbe.cs:5 - the payload carried the character itself", invisible, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task ReadText_WhenARangesReadIsClipped_ContinuesWithTheRangesStillUnread()
    {
        const string Probe = "terse-ranges-probe.txt";
        var content = string.Join("\n", Enumerable.Range(1, 400).Select(index => "body line " + index.ToString(CultureInfo.InvariantCulture)));

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content });

        try
        {
            var clipped = await server.CallAsync("read_text", new() { ["path"] = Probe, ["ranges"] = new[] { "1-100", "300-400" }, ["maxChars"] = 300 });

            Assert.Contains("next: ranges=[\"", clipped, StringComparison.Ordinal);
            Assert.Contains("\"300-400\"]", clipped, StringComparison.Ordinal);
            Assert.DoesNotContain("next: startLine=", clipped, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_OverAReadOnlyFile_AnswersReadOnlyNamingTheFileAndLeavesItUntouched()
    {
        var directory = Directory.CreateTempSubdirectory("terse-readonly-");
        var path = Path.Combine(directory.FullName, "Notes.md");
        await File.WriteAllTextAsync(path, "before\n", TestContext.Current.CancellationToken);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        try
        {
            var text = await server.CallAsync("write_text", new() { ["path"] = path, ["content"] = "after\n", ["force"] = true });

            Assert.StartsWith("ERROR ReadOnly: ", text, StringComparison.Ordinal);
            Assert.Contains("Notes.md' is read-only", text, StringComparison.Ordinal);
            Assert.Contains("remedy: clear the mark only if the file is meant to be edited", text, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidArgument", text, StringComparison.Ordinal);
            Assert.Equal("before\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task EditText_TwoParallelEditsOfOneMarkdownFile_NeverAnswerAppliedForAnEditTheFileLost()
    {
        const string Probe = "ParallelEditProbe.md";

        try
        {
            for (var round = 0; round < 10; round++)
            {
                var reset = await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\n", ["overwrite"] = true });

                Assert.DoesNotContain("ERROR", reset, StringComparison.Ordinal);

                var answers = await Task.WhenAll(
                    server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "ALPHA" }),
                    server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "beta", ["newText"] = "BETA" }));
                var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

                Assert.All(answers, answer => Assert.True(!answer.StartsWith("ERROR", StringComparison.Ordinal) || answer.StartsWith("ERROR EditConflict", StringComparison.Ordinal), answer));
                Assert.Equal(!answers[0].StartsWith("ERROR", StringComparison.Ordinal), after.Contains("ALPHA", StringComparison.Ordinal));
                Assert.Equal(!answers[1].StartsWith("ERROR", StringComparison.Ordinal), after.Contains("BETA", StringComparison.Ordinal));
            }
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadText_OfACSharpRange_KeepsBlankLinesAndNumbersTheFirstLineEveryTenthAndEachJump(bool verbose)
    {
        const string Expected = "\n3: public sealed class OrderBook\n{\n"
            + "    private readonly Dictionary<string, List<Order>> bySymbol = [with(StringComparer.Ordinal)];\n\n"
            + "    public int SymbolCount => bySymbol.Count;\n\n"
            + "    public void Add(Order order)\n"
            + "10:     {\n        if (!bySymbol.TryGetValue(order.Symbol, out var orders))\n        {\n"
            + "43:         return total;\n    }";

        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
            ["ranges"] = new[] { "3-12", "43-44" },
            ["verbose"] = verbose,
        });

        Assert.Contains(Expected, text, StringComparison.Ordinal);
        Assert.DoesNotContain("condensed=true", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithSeveralQueriesAndAnExpressionSpanningBlankLines_ReportsEachLineOnce()
    {
        var text = await server.CallAsync("search_regex", new() { ["queries"] = new[] { "^\\s*public ", "^using " }, ["glob"] = "src/**/OrderBook.cs" });
        var located = text.Split('\n')
            .Where(line => line.Contains(".cs:", StringComparison.Ordinal))
            .Select(line => line[..line.IndexOf("  ", StringComparison.Ordinal)])
            .ToList();

        Assert.NotEmpty(located);
        Assert.Equal(located.Count, located.Distinct(StringComparer.Ordinal).Count());
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"{located.Count} matches"), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayLandsOnceTheCalleeDoes()
    {
        const string Probe = "src/Fixture.Trading/EditDeferredProbe.cs";
        const string Seed = "namespace Fixture.Trading;\n\npublic sealed class EditDeferredProbe\n{\n    public int Values => 0;\n\n    public int Spare => 0;\n}\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Seed, ["force"] = true });
        try
        {
            var preview = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "public int Values => 0;",
                ["newText"] = "public int Values => Counted();",
                ["dryRun"] = true,
            });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.Contains("would be rolled back as issued", preview, StringComparison.Ordinal);
            Assert.Matches(@"^retryWith=r\d+$", last);

            await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "public int Spare => 0;", ["newText"] = "private static int Counted() => 1;" });
            var applied = await server.CallAsync("edit_text", new() { ["retryWith"] = last["retryWith=".Length..] });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.False(applied.Contains("ERROR", StringComparison.Ordinal), applied);
            Assert.Contains("public int Values => Counted();", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task EditText_ReplayingAPreviewTokenWhoseEditAlreadyLanded_SkipsItAndNamesItInsteadOfApplyingItTwice()
    {
        const string Probe = "ReplayProbe.txt";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nomega\n" });
        try
        {
            var preview = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "alpha beta", ["dryRun"] = true });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.EndsWith(" applies this preview", last, StringComparison.Ordinal);

            await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "alpha beta" });
            var replayed = await server.CallAsync("edit_text", new() { ["retryWith"] = last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)] });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("0 files changed", replayed, StringComparison.Ordinal);
            Assert.Contains("NOTE held edit 1 skipped", replayed, StringComparison.Ordinal);
            Assert.Contains("alpha beta", after, StringComparison.Ordinal);
            Assert.DoesNotContain("beta beta", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ReplayingABatchTokenWithOneEditAlreadyLanded_AppliesOnlyTheOther()
    {
        const string Probe = "ReplayBatchProbe.txt";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nomega\n" });
        try
        {
            var preview = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[] { new Dictionary<string, object?> { ["oldText"] = "alpha", ["newText"] = "alpha beta" }, new Dictionary<string, object?> { ["oldText"] = "omega", ["newText"] = "omega psi" } },
                ["dryRun"] = true,
            });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "alpha beta" });
            var replayed = await server.CallAsync("edit_text", new() { ["retryWith"] = last["retryWith=".Length..last.IndexOf(' ', StringComparison.Ordinal)] });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("NOTE held edit 1 skipped", replayed, StringComparison.Ordinal);
            Assert.DoesNotContain("held edit 2", replayed, StringComparison.Ordinal);
            Assert.Contains("omega psi", after, StringComparison.Ordinal);
            Assert.DoesNotContain("beta beta", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ADryRunWhoseNewTextQuotesTheRollbackPhrase_StillHoldsALandingToken()
    {
        const string Probe = "RollbackPhraseProbe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Notes\n\nalpha\n" });
        try
        {
            var preview = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "a dryRun that would be rolled back prints a token", ["dryRun"] = true });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');

            Assert.EndsWith(" applies this preview", last, StringComparison.Ordinal);
            Assert.DoesNotContain("would be rolled back as issued", preview, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }
}
