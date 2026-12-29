

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class TruncationAndScopeE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task SearchSymbols_WhenTheCapIsHit_SaysItTruncatedAndNamesTheRealTotal()
    {
        var capped = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "Order",
            ["maxResults"] = 1,
        });

        var full = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "Order",
            ["maxResults"] = 200,
        });

        Assert.Contains(" truncated", capped, StringComparison.Ordinal);
        Assert.Contains("narrow with", capped, StringComparison.Ordinal);
        Assert.Equal(Total(full), Total(capped));
        Assert.StartsWith("1/", capped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WhenEverythingFits_SaysItDidNotTruncate()
    {
        var text = await server.CallAsync("search_symbols", new()
        {
            ["query"] = "OrderService",
            ["maxResults"] = 200,
        });

        Assert.StartsWith("1 symbols", text, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFilesAndSearch_SkipANestedAgentWorktree()
    {
        var worktrees = Path.Combine(TerseServerFixture.FixtureRoot, ".claude", "worktrees");
        var nested = Path.Combine(worktrees, "probe");

        Directory.CreateDirectory(nested);
        await File.WriteAllTextAsync(
            Path.Combine(nested, "ShadowCopy.cs"),
            "namespace Shadow; public sealed class ShadowMarkerType { }\n",
            TestContext.Current.CancellationToken);

        try
        {
            var files = await server.CallAsync("find_files", new() { ["glob"] = "**/*.cs", ["maxResults"] = 500 });
            var text = await server.CallAsync("search_text", new() { ["query"] = "ShadowMarkerType" });

            Assert.DoesNotContain("ShadowCopy.cs", files, StringComparison.Ordinal);
            Assert.Contains("0 matches", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(nested, recursive: true);
        }
    }

    [Fact]
    public async Task SearchText_AcceptsQueryAsWellAsPattern()
    {
        var byQuery = await server.CallAsync("search_text", new()
        {
            ["query"] = "namespace",
            ["glob"] = "**/*.cs",
        });

        Assert.Contains("OrderBook.cs:1  namespace Fixture.Trading;", byQuery, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", byQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithNeitherQueryNorPattern_ReportsAStructuredErrorWithARemedy()
    {
        var text = await server.CallAsync("search_text", []);

        Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.Contains("query", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithUsings_ListsTheFilesOwnUsingDirectives()
    {
        var text = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/Localization.cs",
            ["usings"] = true,
        });

        Assert.Contains("usings: System.Globalization", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithoutUsings_StaysSilentAboutThem()
    {
        var text = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/Localization.cs",
        });

        Assert.DoesNotContain("usings:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithHeadings_PrintsTheGitHubAnchorSlug()
    {
        var file = Path.Combine(Path.GetTempPath(), "terse-headings.md");

        await File.WriteAllTextAsync(file, "# 🚫 Where TerseSharp sits\n\nbody\n", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("read_text", new()
            {
                ["path"] = file,
                ["headings"] = true,
            });

            Assert.Contains("#-where-tersesharp-sits", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Analyze_WithAGlob_ScopesToTheMatchingFiles()
    {
        var text = await server.CallAsync("analyze", new()
        {
            ["path"] = "src/Fixture.Trading/*.cs",
            ["includeDeadCode"] = false,
        });

        Assert.Contains("engines=compiler", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithAGlob_StillFindsDeadCodeInsideTheScope()
    {
        var scoped = await server.CallAsync("analyze", new()
        {
            ["path"] = "src/Fixture.Trading/*.cs",
            ["ids"] = "TERSE001",
        });

        Assert.Contains("TERSE001", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithChanged_DoesNotLeakDeadCodeFromUntouchedFiles()
    {
        var text = await server.CallAsync("analyze", new()
        {
            ["path"] = "src/Fixture.Trading/Order.cs",
            ["ids"] = "TERSE001",
        });

        Assert.DoesNotContain("OrderService.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_WithAGlobThatMatchesNothing_ReportsAStructuredError()
    {
        var text = await server.CallAsync("analyze", new()
        {
            ["path"] = "src/Fixture.Trading/*.nothing",
        });

        Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyze_SinceLastWithChanged_KeepsTheSolutionBaselineIntact()
    {
        var touched = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "Order.cs");
        var written = File.GetLastWriteTimeUtc(touched);

        await server.CallAsync("analyze", new() { ["sinceLast"] = true });
        File.SetLastWriteTimeUtc(touched, DateTime.UtcNow);

        try
        {
            var scoped = await server.CallAsync("analyze", new() { ["sinceLast"] = true, ["changed"] = true });
            var again = await server.CallAsync("analyze", new() { ["sinceLast"] = true });

            Assert.DoesNotContain("FIXED", scoped, StringComparison.Ordinal);
            Assert.Contains("0 new diagnostics", again, StringComparison.Ordinal);
        }
        finally
        {
            File.SetLastWriteTimeUtc(touched, written);
        }
    }

    [Fact]
    public async Task Analyze_WithChanged_ScopesToTheModifiedFiles()
    {
        var project = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading");
        var touched = Path.Combine(project, "Order.cs");
        var stamps = Directory
            .EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.GetLastWriteTimeUtc, StringComparer.Ordinal);

        foreach (var file in stamps.Keys)
            File.SetLastWriteTimeUtc(file, DateTime.UnixEpoch);

        File.SetLastWriteTimeUtc(touched, DateTime.UtcNow);
        try
        {
            var text = await server.CallAsync("analyze", new() { ["changed"] = true, ["ids"] = "TERSE001" });

            Assert.DoesNotContain("OrderService.cs", text, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var (file, stamp) in stamps)
                File.SetLastWriteTimeUtc(file, stamp);
        }
    }

    [Fact]
    public async Task Analyze_WithChangedAndNothingModified_ReportsAStructuredError()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        var text = await solution.CallAsync("analyze", new() { ["changed"] = true, ["path"] = "src/Fixture.Trading/Awkward.cs" });

        Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }
    [Fact]
    public async Task ReadText_WithRepeatedHeadings_NumbersTheAnchorsLikeGitHub()
    {
        var file = Path.Combine(Path.GetTempPath(), "terse-repeated-headings.md");

        await File.WriteAllTextAsync(file, "## Added\n\na\n\n## Added\n\nb\n\n## Added\n\nc\n", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = file, ["headings"] = true });

            Assert.Contains("#added\n", text, StringComparison.Ordinal);
            Assert.Contains("#added-1", text, StringComparison.Ordinal);
            Assert.Contains("#added-2", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task SearchRegex_AnchorsEachLineNotTheWholeFile()
    {
        var text = await server.CallAsync("search_regex", new()
        {
            ["query"] = "^namespace Fixture",
            ["glob"] = "**/*.cs",
        });

        var matches = int.Parse(text.Split(' ')[0], CultureInfo.InvariantCulture);

        Assert.True(matches > 0, text);
        Assert.Contains("namespace Fixture.Trading;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_WithDiscover_ListsCandidatesWithoutLoading()
    {
        var text = await server.CallAsync("load_workspace", new()
        {
            ["path"] = TerseServerFixture.FixtureRoot,
            ["discover"] = true,
        });

        Assert.Contains("candidates", text, StringComparison.Ordinal);
        Assert.Contains(".csproj", text, StringComparison.Ordinal);
        Assert.DoesNotContain("elapsedMs=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_NeverEmitsMoreRecordsThanMaxResults()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "Order", ["maxResults"] = 3 });
        var records = text.Split('\n').Count(line => line.Contains("  EXACT ", StringComparison.Ordinal));

        Assert.True(records <= 3, text);
    }

    [Fact]
    public async Task LoadWorkspace_ReportsWarningsSeparatelyFromFailures()
    {
        var text = await server.CallAsync("workspace_status", new() { ["verbose"] = true });

        Assert.Contains("warnings=", text, StringComparison.Ordinal);
    }

    private static string Total(string response)
    {
        var newline = response.IndexOf('\n');
        var summary = response[..(newline < 0 ? response.Length : newline)];
        var slash = summary.IndexOf('/', StringComparison.Ordinal);
        var counted = slash < 0 ? summary : summary[(slash + 1)..];

        return counted[..counted.IndexOf(' ', StringComparison.Ordinal)];
    }

    [Fact]
    public async Task FindFiles_WhenTheOverflowFitsTheSlack_ReturnsTheWholeListInsteadOfASteer()
    {
        var full = await server.CallAsync("find_files", new()
        {
            ["glob"] = "**/*.cs",
            ["maxResults"] = 500,
        });

        var total = int.Parse(Total(full), CultureInfo.InvariantCulture);
        Assert.True(total >= 11, "the fixture needs enough .cs files for a near-miss cap to carry slack");

        var nearMiss = await server.CallAsync("find_files", new()
        {
            ["glob"] = "**/*.cs",
            ["maxResults"] = total - 1,
        });

        Assert.DoesNotContain("truncated", nearMiss, StringComparison.Ordinal);
        Assert.StartsWith(
            total.ToString(CultureInfo.InvariantCulture) + " files",
            nearMiss,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindFiles_WhenTheOverflowExceedsTheSlack_StillTruncatesAndSteers()
    {
        var full = await server.CallAsync("find_files", new()
        {
            ["glob"] = "**/*.cs",
            ["maxResults"] = 500,
        });

        var total = int.Parse(Total(full), CultureInfo.InvariantCulture);

        var capped = await server.CallAsync("find_files", new()
        {
            ["glob"] = "**/*.cs",
            ["maxResults"] = total / 2,
        });

        Assert.Contains(" truncated", capped, StringComparison.Ordinal);
        Assert.Equal(Total(full), Total(capped));
    }

    [Fact]
    public async Task ReadText_WithAStartLinePastTheEnd_SaysSoAndNamesTheTotal()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["startLine"] = 9000,
        });

        Assert.Contains("startLine=9000 is past the last line (total=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadWorkspace_WithADirectoryHoldingASolutionAndItsFilter_LoadsTheSolution()
    {
        var named = await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx") });
        var directory = await server.CallAsync("load_workspace", new() { ["path"] = TerseServerFixture.FixtureRoot });

        Assert.DoesNotContain("ERROR", directory, StringComparison.Ordinal);
        Assert.DoesNotContain(".slnf", directory, StringComparison.Ordinal);
        Assert.EndsWith("FixtureSolution.slnx", Loaded(directory)[0], StringComparison.Ordinal);
        Assert.StartsWith("projects=1 documents=", Loaded(directory)[1], StringComparison.Ordinal);
        Assert.Equal(Loaded(named), Loaded(directory));
    }

    private static string[] Loaded(string answer) => [.. answer.Split('\n').Take(2)];

    [Fact]
    public async Task LoadWorkspace_WithADirectoryHoldingTwoProjects_ListsThemAsPathsToPass()
    {
        var directory = Directory.CreateTempSubdirectory("terse-e2e-dir-load-").FullName;

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Alpha.csproj"), "<Project />", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(directory, "Beta.csproj"), "<Project />", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("load_workspace", new() { ["path"] = directory });

            Assert.StartsWith("ERROR InvalidArgument:", text, StringComparison.Ordinal);
            Assert.Contains("holding 2 candidates", text, StringComparison.Ordinal);
            Assert.Contains(Path.Join(directory, "Alpha.csproj"), text, StringComparison.Ordinal);
            Assert.Contains(Path.Join(directory, "Beta.csproj"), text, StringComparison.Ordinal);
            Assert.DoesNotContain("FileNotFoundException", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory);
        }
    }

    [Fact]
    public async Task LoadWorkspace_WithADirectoryHoldingNoSolutionDirectly_PointsAtDiscover()
    {
        var directory = Directory.CreateTempSubdirectory("terse-e2e-dir-load-").FullName;

        try
        {
            var text = await server.CallAsync("load_workspace", new() { ["path"] = directory });

            Assert.StartsWith("ERROR InvalidArgument:", text, StringComparison.Ordinal);
            Assert.Contains("no .slnx, .sln, .slnf or .csproj directly in it", text, StringComparison.Ordinal);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"load_workspace path={directory} discover=true"), text, StringComparison.Ordinal);
            Assert.DoesNotContain("search_symbols", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory);
        }
    }

    [Fact]
    public async Task SearchRegex_OverACrlfFile_AnchorsDollarAtTheEndOfEachLineOnBothEngines()
    {
        var directory = Directory.CreateTempSubdirectory("terse-crlf-").FullName;

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "CHANGES.md"), "## [1.0.0]\r\n\r\n### Added\r\n\r\n- one\r\n\r\n### Fixed\r\n", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("search_regex", new()
            {
                ["queries"] = new[] { "^### (Added|Fixed)$", "^### (?=Fixed)Fixed$" },
                ["root"] = directory,
            });

            Assert.Contains("### Added", text, StringComparison.Ordinal);
            Assert.Contains("q1,q2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("0 matches", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory);
        }
    }

    [Fact]
    public async Task LoadWorkspace_WithADirectoryHoldingASolutionAndItsMacTwin_LoadsTheHostsAndNamesTheSkipped()
    {
        var directory = Directory.CreateTempSubdirectory("terse-e2e-host-pick-").FullName;
        var ct = TestContext.Current.CancellationToken;

        try
        {
            const string Solution = "<Solution><Project Path=\"Probe.csproj\" /></Solution>";
            await File.WriteAllTextAsync(Path.Combine(directory, "Probe.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "App.slnx"), Solution, ct);
            await File.WriteAllTextAsync(Path.Combine(directory, "App.Mac.slnx"), Solution, ct);
            var picked = OperatingSystem.IsMacOS() ? "App.Mac.slnx" : "App.slnx";
            var skipped = OperatingSystem.IsMacOS() ? "App.slnx" : "App.Mac.slnx";

            var text = await server.CallAsync("load_workspace", new() { ["path"] = directory, ["name"] = "hostpick" });

            Assert.DoesNotContain("holding 2 candidates", text, StringComparison.Ordinal);
            Assert.StartsWith(picked, text, StringComparison.Ordinal);
            Assert.Contains("picked=" + picked + " skipped=" + skipped, text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("unload_workspace", new() { ["workspace"] = "hostpick" });
            TerseTempSolution.Delete(directory);
        }
    }
}
