using TerseSharp.Server.Reports;
using static TerseSharp.UnitTests.Reports.SessionLines;

namespace TerseSharp.UnitTests.Reports;

public sealed class UsageScanTests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-report-tests", Guid.NewGuid().ToString("N"));

    private string Sessions => Path.Combine(home, "projects");

    public void Dispose()
    {
        if (Directory.Exists(home))
            Directory.Delete(home, recursive: true);
    }

    [Fact]
    public async Task RunAsync_ForAnErrorFollowedByABuiltIn_CountsTheErrorAndTheFallbackAtTheirLines()
    {
        var path = await WriteAsync(Sessions, "one", Call("a", Terse("find_usages")), Answer("a", "ERROR SymbolNotFound: no 'Pay'\nremedy: x"), Call("b", "Grep"), Call("c", "Read"));

        var usage = await ScanAsync();

        Assert.Equal(1, usage.Calls["find_usages"]);
        Assert.Equal(1, usage.TotalCalls);
        Assert.Equal(
            [(Signal.Refused, "find_usages", "SymbolNotFound", path, 1L), (Signal.Fallback, "find_usages", "SymbolNotFound", path, 3L)],
            usage.Sightings.Select(Flat));
    }

    [Fact]
    public async Task RunAsync_WhenTheAgentRetriesWithTerse_CountsNoFallback()
    {
        await WriteAsync(Sessions, "one", Call("a", Terse("find_usages")), Answer("a", "ERROR SymbolNotFound: x"), Call("b", Terse("search_symbols")), Answer("b", "1 symbols"), Call("c", "Read"));

        var usage = await ScanAsync();

        Assert.Equal([Signal.Refused], usage.Sightings.Select(sighting => sighting.Finding.Signal));
    }

    [Fact]
    public async Task RunAsync_ForAnUndoneEdit_NamesTheEditAndNotTheCallBetween()
    {
        await WriteAsync(Sessions, "one", Call("a", Terse("rename_symbol")), Call("b", Terse("run_tests")), Call("c", Terse("undo_last_change")), Call("d", Terse("undo_last_change")));

        var usage = await ScanAsync();

        Assert.Equal(new Finding(Signal.Undone, "rename_symbol", string.Empty), Assert.Single(usage.Sightings).Finding);
    }

    [Fact]
    public async Task RunAsync_ForTextBlamingTheTool_SeparatesTheUserFromTheAgentAndSkipsHarnessText()
    {
        await WriteAsync(
            Sessions,
            "one",
            User("terse is wrong before any call"),
            Call("a", Terse("find_usages")),
            Agent("The terse answer is wrong, it missed a caller."),
            User("that is a terse bug"),
            Meta("terse is wrong"),
            User("<task-notification>terse is wrong</task-notification>"),
            Agent("The build is wrong."));

        var usage = await ScanAsync();

        Assert.Equal([Signal.Doubted, Signal.Corrected], usage.Sightings.Select(sighting => sighting.Finding.Signal));
        Assert.All(usage.Sightings, sighting => Assert.Equal("find_usages", sighting.Finding.Tool));
    }

    [Fact]
    public async Task RunAsync_CountsOnlyTerseCallsInsideTheWindow_EachIdOnce()
    {
        await WriteAsync(Sessions, "one", Call("old", Terse("build"), Now.AddDays(-8)), Call("a", Terse("build")), Call("other", "mcp__gitlab__build"), Call("odd", Terse("not_a_tool")));
        await WriteAsync(Sessions, "fork", Call("a", Terse("build")), Call("b", Terse("build")));

        var usage = await ScanAsync();

        Assert.Equal(2, usage.Calls["build"]);
        Assert.Equal(2, usage.TotalCalls);
        Assert.Equal(2, usage.Sessions);
    }

    [Fact]
    public async Task RunAsync_ForABrokenLineAndALineWiderThanTheBuffer_CountsTheFirstAndReadsTheSecond()
    {
        await WriteAsync(Sessions, "one", "{\"message\": broken", User(new string('x', 3 * 1024 * 1024)), Call("a", Terse("build")), Answer("a", "ERROR Timeout: x"));

        var usage = await ScanAsync();

        Assert.Equal(1, usage.Unreadable);
        Assert.Equal(3, Assert.Single(usage.Sightings).Line);
        Assert.Equal("Timeout", usage.Sightings[0].Finding.Error);
    }

    [Fact]
    public async Task RunAsync_ForALineHoldingHalfASurrogatePair_CountsItUnreadableAndReadsTheRest()
    {
        await WriteAsync(Sessions, "one", Call("a", Terse("build")), Agent("cut in an emoji HALF").Replace("HALF", "\\ud83d", StringComparison.Ordinal), Answer("a", "ERROR Timeout: x"));

        var usage = await ScanAsync();

        Assert.Equal(1, usage.Unreadable);
        Assert.Equal("Timeout", Assert.Single(usage.Sightings).Finding.Error);
    }

    [Fact]
    public async Task RunAsync_ForTheSameFolderNamedTwice_ReadsItOnce()
    {
        await WriteAsync(Sessions, "one", Call("a", Terse("build")));

        var usage = await UsageScan.RunAsync(home, [Sessions, Sessions + Path.DirectorySeparatorChar], 7, Now, TestContext.Current.CancellationToken);

        Assert.Equal(1, usage.Sessions);
        Assert.Equal(["SecretApp"], usage.Projects);
    }

    private Task<Usage> ScanAsync() => UsageScan.RunAsync(home, [Sessions], 7, Now, TestContext.Current.CancellationToken);

    private static (Signal, string, string, string, long) Flat(Sighting sighting) =>
        (sighting.Finding.Signal, sighting.Finding.Tool, sighting.Finding.Error, sighting.Path, sighting.Line);
}
