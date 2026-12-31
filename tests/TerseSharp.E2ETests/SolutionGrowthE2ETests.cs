namespace TerseSharp.E2ETests;

[CollectionDefinition(nameof(MeasuredAlone), DisableParallelization = true)]
public sealed class MeasuredAlone;

[Collection(nameof(MeasuredAlone))]
public sealed class SolutionGrowthE2ETests
{
    private const int FreeKilobytes = 128;
    private const int FreeMilliseconds = 60;
    private const string Path = "Part0/Item7.cs";
    private const string Type = "Part0.Item0x7";

    private static readonly GrownStep[] Steps =
    [
        new("get_symbol_source by name", "get_symbol_source", 2, new() { ["symbolId"] = Type + ".Total" }),
        new("search_symbols", "search_symbols", 3, new() { ["query"] = "Item0x7" }),
        new("find_usages", "find_usages", 3, new() { ["symbolId"] = Type + ".Weighed" }),
        new("read_text", "read_text", 1.5, new() { ["path"] = Path, ["lines"] = "1-20" }),
        new("get_file_outline", "get_file_outline", 1.5, new() { ["path"] = Path }),
        new("get_symbol_source with a path", "get_symbol_source", 1.5, new() { ["symbolId"] = "Item0x7.Total", ["path"] = Path }),
        new("edit_text in a body", "edit_text", 2, new() { ["path"] = Path, ["oldText"] = "return total;", ["newText"] = "return total + 1;", ["dryRun"] = true, ["allowPolicy"] = true }),
        new("edit_text in a part another file constructs", "edit_text", 2, new() { ["path"] = "Part0/Split.cs", ["oldText"] = "return count;", ["newText"] = "return count + 1;", ["dryRun"] = true, ["allowPolicy"] = true }),
        new("add_member private", "add_member", 2, new() { ["typeSymbolId"] = Type, ["declaration"] = "private static int Probe() => 1;", ["dryRun"] = true, ["allowPolicy"] = true }),
        new("find_files by name", "find_files", 4, new() { ["name"] = "item7.cs", ["maxResults"] = 3 }),
    ];

    [Fact]
    public async Task EveryPreciseTool_CostsAboutTheSameInASolutionFifteenTimesTheSize()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var small = new GrownSolution(projects: 2, filesPerProject: 20);
        await using var large = new GrownSolution(projects: 10, filesPerProject: 60);

        var before = await small.MeasureAsync(Steps, cancellationToken);
        var after = await large.MeasureAsync(Steps, cancellationToken);
        string[] grown = [.. Steps.SelectMany(step => Grown(step, before[step.Name], after[step.Name]))];

        Assert.True(grown.Length is 0, string.Join('\n', grown));
    }

    private static IEnumerable<string> Grown(GrownStep step, Cost small, Cost large)
    {
        if (large.Kilobytes > Math.Max(small.Kilobytes * step.Growth, small.Kilobytes + FreeKilobytes))
            yield return string.Create(CultureInfo.InvariantCulture, $"{step.Name}: {small.Kilobytes} KB -> {large.Kilobytes} KB, at most x{step.Growth}");

        if (large.Milliseconds > Math.Max(small.Milliseconds * step.Growth * 2, small.Milliseconds + FreeMilliseconds))
            yield return string.Create(CultureInfo.InvariantCulture, $"{step.Name}: {small.Milliseconds} ms -> {large.Milliseconds} ms, at most x{step.Growth * 2}");
    }
}
