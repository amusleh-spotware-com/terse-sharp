namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class SearchSpansE2ETests(TerseServerFixture server)
{
    private const string OrderFile = "src/Fixture.Trading/Order.cs";

    [Fact]
    public async Task SearchRegex_WithMatchesOnly_PrintsEveryMatchOfALine()
    {
        var text = await server.CallAsync("search_regex", new() { ["query"] = @"string \w+|decimal \w+", ["glob"] = OrderFile, ["matchesOnly"] = true });

        Assert.StartsWith("1 matches\n", text, StringComparison.Ordinal);
        Assert.Contains("2 matches on the 1 line(s) shown", text, StringComparison.Ordinal);
        Assert.Contains("Order.cs:3  string Symbol | decimal Volume", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchRegex_WithMatchesOnlyAndUnique_CountsEveryMatchOfALine()
    {
        var text = await server.CallAsync("search_regex", new() { ["query"] = "ol", ["glob"] = OrderFile, ["matchesOnly"] = true, ["unique"] = true });

        Assert.Contains("unique: 1 distinct match(es) collapsed from the 2 on the 1 line(s) shown", text, StringComparison.Ordinal);
        Assert.Contains("Order.cs:3  ol  x2", text, StringComparison.Ordinal);
    }
}
