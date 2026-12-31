using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DiffLinesEdgeTests
{
    private static readonly string[] Endings = ["\n", "\r\n", "\r\r\n", "\n\n"];
    private static readonly string[] Words = ["", "a", "b", "c", "\r", "long line " ];

    [Theory]
    [InlineData("", "")]
    [InlineData("a", "a\nb")]
    [InlineData("x", "x\nx")]
    [InlineData("x\nx", "x")]
    [InlineData("a\r\nb\r\n", "a\nb\n")]
    [InlineData("a\r\nb\r\nc", "a\r\nX\r\nc")]
    [InlineData("b\nc", "a\nb\nc")]
    [InlineData("a\nb\nc\n", "a\nc\n")]
    [InlineData("a\n", "a\n\n")]
    [InlineData("\r", "\r\n")]
    public void Of_ForTheEdgesOfAFile_ReportsWhatComparingEveryLineReports(string before, string after) => AssertSame(before, after);

    [Fact]
    public void Of_ForThousandsOfRandomEdits_ReportsWhatComparingEveryLineReports()
    {
        var random = new Random(4711);

        for (var round = 0; round < 20_000; round++)
        {
            var before = Drawn(random, random.Next(12));

            AssertSame(before, random.Next(3) is 0 ? Drawn(random, random.Next(12)) : Edited(random, before));
        }
    }

    [Fact]
    public void Of_ForOneChangedLineOfALargeFile_KeepsOnlyThatLine()
    {
        var before = string.Join("\r\n", Enumerable.Range(0, 5000));
        var lines = DiffLines.Of(before, before.Replace("\r\n2500\r\n", "\r\nchanged\r\n", StringComparison.Ordinal));

        Assert.Equal(2500, lines.Skipped);
        Assert.Equal(["2500"], lines.Before);
        Assert.Equal(["changed"], lines.After);
    }

    private static void AssertSame(string before, string after)
    {
        var whole = UnifiedDiff.Report("a.cs", new DiffLines(DiffLines.Lines(before), DiffLines.Lines(after), 0));
        var report = UnifiedDiff.Report("a.cs", before, after);

        Assert.Equal(whole.Text, report.Text);
        Assert.Equal(whole.ChangedLines, report.ChangedLines);
        Assert.Equal(whole.ChangedLines, UnifiedDiff.ChangedLines(before, after));
    }

    private static string Drawn(Random random, int lines)
    {
        var text = new StringBuilder();

        for (var line = 0; line < lines; line++)
            text.Append(Words[random.Next(Words.Length)]).Append(random.Next(5) is 0 ? Endings[random.Next(Endings.Length)] : "\n");

        return text.Append(Words[random.Next(Words.Length)]).ToString();
    }

    private static string Edited(Random random, string text)
    {
        var start = random.Next(text.Length + 1);
        var length = random.Next(Math.Min(6, text.Length - start) + 1);

        return text.Remove(start, length).Insert(start, Drawn(random, random.Next(3)));
    }
}
