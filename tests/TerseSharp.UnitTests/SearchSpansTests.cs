using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SearchSpansTests
{
    [Fact]
    public async Task MatchesOnly_WithSeveralMatchesOnALine_PrintsEachAndStillCountsLines()
    {
        var text = await SearchAsync("A1 A2 A3\nnone\nB A4\n", unique: false, @"A\d");

        Assert.StartsWith("2 matches\n", text, StringComparison.Ordinal);
        Assert.Contains("\n4 matches on the 2 line(s) shown - the count above is matching lines\n", text, StringComparison.Ordinal);
        Assert.Contains("\nids.txt:1  A1 | A2 | A3\nids.txt:3  A4", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchesOnly_WithOneMatchPerLine_AddsNoSecondCount()
    {
        var text = await SearchAsync("A1\nA2\n", unique: false, @"A\d");

        Assert.StartsWith("2 matches\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("line(s) shown", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchesOnlyAndUnique_CountsEveryMatchOfALine()
    {
        var text = await SearchAsync("A1 A2 A1\nA1\n", unique: true, @"A\d");

        Assert.Contains("unique: 2 distinct match(es) collapsed from the 4 on the 2 line(s) shown", text, StringComparison.Ordinal);
        Assert.Contains("\nids.txt:1  A1  x3\nids.txt:1  A2", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchesOnly_WithAnExpressionThatAlsoMatchesNothing_PrintsNoBlankMatch()
    {
        var text = await SearchAsync("ab x xx\n", unique: false, "x*");

        Assert.Contains("\nids.txt:1  x | xx", text, StringComparison.Ordinal);
        Assert.DoesNotContain("|  |", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchesOnly_WithSeveralExpressions_PrintsTheMatchesOfEach()
    {
        var joined = await SearchAsync("B1 A1 A2\n", unique: false, @"A\d", @"B\d");
        var separate = await SearchAsync("B1 A1 A2\n", unique: true, @"A\d", @"B\d");

        Assert.Contains("\nids.txt:1  q1,q2 A1 | A2 | B1", joined, StringComparison.Ordinal);
        Assert.Contains("\nids.txt:1  q1 A1\nids.txt:1  q1 A2\nids.txt:1  q2 B1", separate, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchesOnly_OnAHugeLine_StopsAndCountsTheRest()
    {
        var text = await SearchAsync(string.Concat(Enumerable.Repeat("A1 ", 1000)), unique: false, @"A\d");

        Assert.Contains("1000 matches on the 1 line(s) shown", text, StringComparison.Ordinal);
        Assert.Contains("A1 | A1  +599 more on this line", text, StringComparison.Ordinal);
        Assert.InRange(text.Length, 2000, 2400);
    }

    [Fact]
    public async Task MatchesOnlyAndUnique_OnAHugeLine_ListsNoMoreThanMaxResultsAndCountsTheRest()
    {
        var text = await SearchAsync(string.Join(' ', Enumerable.Range(1000, 5000)), unique: true, @"\d+");

        Assert.Contains("5000 matches on the 1 line(s) shown", text, StringComparison.Ordinal);
        Assert.Contains("\n100 of the 5000 distinct are listed - narrow the expression, glob= or maxResults=\n", text, StringComparison.Ordinal);
        Assert.Contains("\nids.txt:1  1099", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ids.txt:1  1100", text, StringComparison.Ordinal);
    }

    private static async Task<string> SearchAsync(string content, bool unique, params string[] expressions)
    {
        var folder = Directory.CreateTempSubdirectory("terse-spans-");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "ids.txt"), content, TestContext.Current.CancellationToken);

            var request = new TextSearchRequest([.. expressions], "*", Regex: true, MaxResults: 100, Unique: unique, Root: folder.FullName, MatchesOnly: true);

            return await TextSearchService.SearchOutsideAsync(request, TestContext.Current.CancellationToken);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
