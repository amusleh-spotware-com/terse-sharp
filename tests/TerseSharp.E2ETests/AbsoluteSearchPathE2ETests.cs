namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class AbsoluteSearchPathE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task SearchTextAndSearchRegex_WithAnAbsoluteFileOutsideEveryWorkspace_ReadItInsteadOfAnsweringZero()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-");

        try
        {
            var file = Path.Join(directory.FullName, "pass4.txt");
            await File.WriteAllTextAsync(file, "header\nalpha Total beta\n", TestContext.Current.CancellationToken);

            foreach (var tool in new[] { "search_text", "search_regex" })
            {
                var text = await server.CallAsync(tool, new() { ["query"] = "Total", ["path"] = file });

                Assert.StartsWith("1 matches", text, StringComparison.Ordinal);
                Assert.Contains("outside-workspace", text, StringComparison.Ordinal);
                Assert.Contains("pass4.txt:2  alpha Total beta", text, StringComparison.Ordinal);
            }
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task SearchText_WithAnAbsoluteDirectoryOutsideEveryWorkspace_SearchesEveryFileUnderIt()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-");

        try
        {
            Directory.CreateDirectory(Path.Join(directory.FullName, "dump"));
            await File.WriteAllTextAsync(Path.Join(directory.FullName, "dump", "pass4.txt"), "Total 3\n", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("search_text", new() { ["query"] = "Total", ["path"] = directory.FullName });

            Assert.StartsWith("1 matches", text, StringComparison.Ordinal);
            Assert.Contains("pass4.txt:1  Total 3", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(directory.FullName);
        }
    }

    [Fact]
    public async Task SearchText_WithAnAbsolutePathThatIsNotOnDisk_IsRefusedByNameInsteadOfAnsweringZero()
    {
        var missing = Path.Join(Path.GetTempPath(), "terse-i944-no-such-file-7c1e.txt");
        var text = await server.CallAsync("search_text", new() { ["query"] = "Total", ["path"] = missing });

        Assert.Contains("ERROR DocumentNotFound", text, StringComparison.Ordinal);
        Assert.Contains(missing, text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithAnOutsidePathAmongSeveralPaths_IsRefusedByName()
    {
        var outside = Path.Join(Path.GetTempPath(), "terse-i944-elsewhere.txt");
        var text = await server.CallAsync("search_text", new() { ["query"] = "Total", ["paths"] = new[] { outside, "src/**/*.cs" } });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("lies outside every loaded workspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithAnAbsolutePathInsideTheWorkspace_MatchesThatFile()
    {
        var file = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");
        var text = await server.CallAsync("search_text", new() { ["query"] = "Submit", ["path"] = file });

        Assert.DoesNotContain("0 matches", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("outside-workspace", text, StringComparison.Ordinal);
    }
}
