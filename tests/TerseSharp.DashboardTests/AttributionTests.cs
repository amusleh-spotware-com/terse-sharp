using System.Text.RegularExpressions;

namespace TerseSharp.DashboardTests;

public sealed partial class AttributionTests : IAsyncDisposable
{
    private const string Source = "namespace Shop;\n\npublic static class Cart\n{\n    public static int Total(int first, int second) => first + second;\n}\n";
    private const string Outline = "get_file_outline";

    private static readonly Speaker Main = new("conversation");
    private static readonly Speaker Helper = new("conversation", "helper", "general-purpose");
    private static readonly Speaker Fork = new("conversation", "copy", "fork");
    private static readonly Speaker Next = new("after-clear");
    private static readonly long Whole = TextSize.Of(Source).Tokens + 7 + 1;

    private readonly DashboardHome home = new();

    public ValueTask DisposeAsync() => home.DisposeAsync();

    [Fact]
    public async Task EachAgent_IsMeasuredAgainstItsOwnRead_HoweverManyShareTheServer()
    {
        await using var server = await ServedAsync();

        foreach (var speaker in (Speaker[])[Main, Helper, Next, Main, Helper])
            await server.CallAsync(speaker, Outline, Cart());

        Assert.Equal([Whole, Whole, Whole, 0, 0], (await server.RecordedAsync()).Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task ChangedFile_IsMeasuredAgain_AndTheSameTextSavedAgainIsNot()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(Main, Outline, Cart());
        await WriteAsync(Source);
        await server.CallAsync(Main, Outline, Cart());
        await WriteAsync(Source + "\n");
        await server.CallAsync(Main, Outline, Cart());

        Assert.Equal([Whole, 0, TextSize.Of(Source).Tokens + 8 + 2], (await server.RecordedAsync()).Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task Compaction_GivesTheCreditBackToTheAgentItHappenedTo_AndToNoOther()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(Main, Outline, Cart());
        await server.CallAsync(Helper, Outline, Cart());
        await server.CompactAsync(Helper);
        await server.CallAsync(Main, Outline, Cart());
        await server.CallAsync(Helper, Outline, Cart());

        Assert.Equal([Whole, Whole, 0, Whole], (await server.RecordedAsync()).Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task UnknownAgent_IsNotMeasured_InsteadOfCountingAsALoss()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(null, Outline, Cart());
        await server.CallAsync(null, Outline, Cart());
        await server.CallAsync(Main, Outline, Cart());
        await server.CallAsync(Main, Outline, Cart());

        Assert.Equal([null, null, null, 0], (await server.RecordedAsync()).Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task Fork_ThatMayHoldTheFileAlready_IsNotMeasured_AndANewFileIs()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(Main, Outline, Cart());
        await server.CallAsync(Fork, Outline, Cart());
        await server.CallAsync(Fork, "read_text", new() { ["path"] = "Shop.csproj", ["verbose"] = true });

        var calls = await server.RecordedAsync();

        Assert.Equal([Whole, null], calls.Take(2).Select(static call => call.BaselineTokens));
        Assert.NotNull(calls[^1].BaselineTokens);
    }

    [Fact]
    public async Task BatchOfFilesTheAgentHasRead_AvoidsNothing_AndCostsItsOwnRoundTrip()
    {
        await using var server = await ServedAsync();
        var both = new Dictionary<string, object?> { ["paths"] = new[] { "Cart.cs", "Shop.csproj" }, ["verbose"] = true };

        await server.CallAsync(Main, "read_text", both);
        await server.CallAsync(Main, "read_text", both);
        await server.CallAsync(Helper, "read_text", both);

        Assert.Equal([1, -1, 1], (await server.RecordedAsync()).Select(static call => call.RoundTrips));
    }

    [Fact]
    public async Task EditBatch_CountsWhatLanded_AndARetryCountsWhatItsTokenHeld()
    {
        await using var server = await ServedAsync();

        await File.WriteAllTextAsync(Path.Join(home.Shop, "notes.md"), "one\ntwo\nthree\n", TestContext.Current.CancellationToken);

        await server.CallAsync(Main, "edit_text", new() { ["path"] = "notes.md", ["edits"] = new object[] { Edit("one", "1"), Edit("missing", "x"), Edit("two", "2") } });

        var preview = await server.CallAsync(Main, "edit_text", new() { ["path"] = "notes.md", ["dryRun"] = true, ["edits"] = new object[] { Edit("1", "one"), Edit("2", "two"), Edit("three", "3") } });
        var token = Token.Match(preview).Groups["token"].Value;

        Assert.Contains("changedLines", await server.CallAsync(Main, "edit_text", new() { ["retryWith"] = token }), StringComparison.Ordinal);

        var calls = await server.RecordedAsync();

        Assert.Equal(["ok", "ok", "ok"], calls.Select(static call => call.Outcome));
        Assert.Equal([1, 0, 2], calls.Select(static call => call.RoundTrips));
    }

    [Fact]
    public async Task CallOnAnotherLoadedSolution_CountsForItsRepository_AndItsOwnFile()
    {
        const string Text = "namespace Ledger;\n\npublic static class Book;\n";

        await using var server = await ServedAsync();

        await File.WriteAllTextAsync(Path.Join(home.Ledger, "Ledger.csproj"), DashboardHome.Project, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(home.Ledger, "Cart.cs"), Text, TestContext.Current.CancellationToken);
        await server.CallAsync(Main, "load_workspace", new() { ["path"] = Path.Join(home.Ledger, "Ledger.csproj") });
        await server.CallAsync(Main, Outline, new() { ["paths"] = new[] { "Cart.cs" }, ["workspace"] = "Ledger" });
        await server.CallAsync(Main, Outline, new() { ["paths"] = new[] { Path.Join(home.Ledger, "Cart.cs") } });
        await server.CallAsync(Main, "unload_workspace", new() { ["path"] = Path.Join(home.Ledger, "Ledger.csproj") });

        var calls = await server.RecordedAsync();

        Assert.All(calls, call => Assert.Equal(home.Ledger, call.Repository));
        Assert.Equal([null, TextSize.Of(Text).Tokens + 4 + 1, 0, null], calls.Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task Symbol_IsMeasuredAgainstTheFileThatDeclaresIt_ButNotItsUsages()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(Main, "get_symbol", new() { ["symbolId"] = "Cart.Total" });
        await server.CallAsync(Helper, "get_symbol", new() { ["symbolId"] = "Cart.Total", ["usages"] = true });

        Assert.Equal([Whole, null], (await server.RecordedAsync()).Select(static call => call.BaselineTokens));
    }

    [Fact]
    public async Task Batch_IsRecordedAsTheRoundTripsItAvoided_ButNotAsAPreviewOrAFailure()
    {
        await using var server = await ServedAsync();
        object[] edits = [new { path = "notes.md", newText = "a\nb\n" }, new { path = "more.md", newText = "c\n" }];

        await server.CallAsync(Main, Outline, new() { ["paths"] = new[] { "Cart.cs", "Shop.csproj", "Cart.cs" } });
        await server.CallAsync(Helper, "read_text", new() { ["paths"] = new[] { "Cart.cs", "Shop.csproj" }, ["verbose"] = true });
        await server.CallAsync(Main, "search_text", new() { ["query"] = "Total", ["queries"] = new[] { "Cart", "Shop" } });
        await server.CallAsync(Main, "edit_text", new() { ["edits"] = edits, ["dryRun"] = true });
        await server.CallAsync(Main, "edit_text", new() { ["edits"] = edits });
        await server.CallAsync(Main, "get_symbol_source", new() { ["symbolIds"] = new[] { "Nope.One", "Nope.Two" }, ["ref"] = "main" });

        var calls = await server.RecordedAsync();

        Assert.Equal(["ok", "ok", "ok", "ok", "ok", "InvalidArgument"], calls.Select(static call => call.Outcome));
        Assert.Equal([0, 1, 0, 0, 1, 0], calls.Select(static call => call.RoundTrips));
        Assert.InRange(calls[0].BaselineCharacters ?? 0, Source.Length, Source.Length + 200);
        Assert.All(calls, static call => Assert.Null(call.RepeatedRunMilliseconds));
    }

    [Fact]
    public async Task PartsOfSeveralFiles_AvoidARoundTripForEachButOne_AndClaimNoSaving()
    {
        foreach (var name in (string[])["one.md", "two.md", "three.md"])
            await File.WriteAllTextAsync(Path.Join(home.Shop, name), string.Concat(Enumerable.Repeat("a line of forty characters is here, yes\n", 60)), TestContext.Current.CancellationToken);

        await using var server = await ServedAsync();

        await server.CallAsync(Main, "read_text", new() { ["paths"] = (string[])["one.md", "two.md", "three.md"], ["tail"] = 3 });

        var call = Assert.Single(await server.RecordedAsync());

        Assert.Equal((2, call.OutputTokens), (call.RoundTrips, call.BaselineTokens));
    }

    [Fact]
    public async Task FileClippedInTheMiddleOfABatch_ClaimsNoSavingForWhatItDidNotReturn()
    {
        await File.WriteAllTextAsync(Path.Join(home.Shop, "data.csv"), string.Concat(Enumerable.Repeat("1,2\n", 6_000)), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Join(home.Shop, "notes.txt"), string.Concat(Enumerable.Repeat("a line of forty characters is here, yes\n", 135)), TestContext.Current.CancellationToken);
        await using var server = await ServedAsync();

        await server.CallAsync(Main, "read_text", new() { ["paths"] = (string[])["data.csv", "notes.txt"] });

        var call = Assert.Single(await server.RecordedAsync());

        Assert.Equal([true, false], call.Files.Select(static file => file.Clipped));
        Assert.InRange((call.BaselineTokens - call.OutputTokens) ?? -1, 0, 135 * 2);
        Assert.Equal(1, call.RoundTrips);
    }

    [Fact]
    public async Task RefusedWriteIntoAnotherCheckout_CountsForTheRepositoryThatRefusedIt()
    {
        await using var server = await ServedAsync();

        await server.CallAsync(Main, "write_text", new() { ["path"] = Path.Join(home.Ledger, "new.md"), ["content"] = "a\n" });

        var call = Assert.Single(await server.RecordedAsync());

        Assert.Equal(("OutOfWorkspace", home.Shop), (call.Outcome, call.Repository));
    }

    [Fact]
    public async Task ClippedBatch_FollowedToItsEnd_AvoidsTheFilesLessTheCallsItTook()
    {
        List<string> rest = ["one.md", "two.md", "three.md", "four.md"];
        var files = rest.Count;

        foreach (var name in rest)
            await File.WriteAllTextAsync(Path.Join(home.Shop, name), string.Concat(Enumerable.Repeat("a line of forty characters is here, yes\n", 450)), TestContext.Current.CancellationToken);

        await using var server = await ServedAsync();

        while (rest.Count > 0)
        {
            var lines = (await server.CallAsync(Main, "read_text", new() { ["paths"] = rest.ToArray(), ["verbose"] = true })).Split('\n');
            var only = rest.Count is 1;

            Assert.NotEqual(0, rest.RemoveAll(name => only || lines.Contains(name, StringComparer.Ordinal)));
        }

        var calls = await server.RecordedAsync();

        Assert.InRange(calls.Count, 2, files);
        Assert.Equal(files - calls.Count, calls.Sum(static call => call.RoundTrips));
    }

    [Fact]
    public async Task ClippedRead_ClaimsNoSaving_AndItsContinuationNoLoss()
    {
        const int Characters = 90_000;

        await File.WriteAllTextAsync(Path.Join(home.Shop, "big.json"), string.Concat(Enumerable.Repeat("\"\u00e9\u00e9\u00e9\u00e9\u00e9\u00e9\u00e9\",\n", Characters / 11)), TestContext.Current.CancellationToken);
        await using var server = await ServedAsync();

        await server.CallAsync(Main, "read_text", new() { ["path"] = "big.json" });
        await server.CallAsync(Main, "read_text", new() { ["path"] = "big.json", ["startLine"] = 7_000 });

        Assert.All(await server.RecordedAsync(), static call => Assert.Equal((call.OutputCharacters, call.OutputTokens), (call.BaselineCharacters, call.BaselineTokens)));
    }

    [Fact]
    public async Task RefusedPartOfABatch_CountsAsPrevented_ThoughTheRestLanded()
    {
        await using var server = await ServedAsync();

        var answer = await server.CallAsync(Main, "edit_text", new() { ["edits"] = new object[] { new { path = "open.md", newText = "a\n" }, new { path = "../outside.md", newText = "b\n" } } });
        var call = Assert.Single(await server.RecordedAsync());

        Assert.True(File.Exists(Path.Join(home.Shop, "open.md")), answer);
        Assert.False(File.Exists(Path.Join(home.Shop, "../outside.md")), answer);
        Assert.Equal(("ok", "OutOfWorkspace", 0), (call.Outcome, call.RefusedPart, call.RoundTrips));
    }

    [GeneratedRegex(@"retryWith=(?<token>r\d+)")]
    private static partial Regex Token { get; }

    private static object Edit(string from, string to) => new { oldText = from, newText = to };

    private static Dictionary<string, object?> Cart() => new() { ["path"] = "Cart.cs" };

    private Task WriteAsync(string text) => File.WriteAllTextAsync(Path.Join(home.Shop, "Cart.cs"), text, TestContext.Current.CancellationToken);

    private async Task<RecordingServer> ServedAsync()
    {
        await WriteAsync(Source);
        await File.WriteAllTextAsync(Path.Join(home.Shop, "Shop.csproj"), DashboardHome.Project, TestContext.Current.CancellationToken);

        return await RecordingServer.StartAsync(home);
    }
}
