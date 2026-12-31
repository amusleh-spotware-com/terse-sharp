using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DiffLinesTests
{
    private static readonly string[] Pieces = ["a", "b", "c", "\n", "\n", "\r\n", "\r", "a\n", "b\n", "b\r\n", "longer line\n"];

    [Fact]
    public void Report_OfOnlyTheLinesThatDiffer_IsTheReportOfAllLines()
    {
        var random = new Random(3);

        for (var round = 0; round < 20_000; round++)
        {
            var before = Text(random, random.Next(14));
            var after = Changed(random, before);

            Assert.Equal(
                UnifiedDiff.Report("p", new DiffLines(DiffLines.Lines(before), DiffLines.Lines(after), 0)),
                UnifiedDiff.Report("p", before, after));
        }
    }

    [Fact]
    public void Of_OneChangedLineOfAThousand_KeepsThatLineAlone()
    {
        var before = string.Concat(Enumerable.Range(0, 1000).Select(static line => $"line {line}\r\n"));
        var lines = DiffLines.Of(before, before.Replace("line 500\r", "line x\r", StringComparison.Ordinal));

        Assert.Equal(["line 500"], lines.Before);
        Assert.Equal(["line x"], lines.After);
        Assert.Equal(500, lines.Skipped);
    }

    private static string Text(Random random, int pieces) =>
        string.Concat(Enumerable.Range(0, pieces).Select(_ => Pieces[random.Next(Pieces.Length)]));

    private static string Changed(Random random, string text)
    {
        var from = random.Next(text.Length + 1);
        var to = random.Next(from, text.Length + 1);
        var padding = random.Next(8) is 0 ? new string('x', 3000) + "\n" : string.Empty;

        return random.Next(6) switch
        {
            0 => text,
            1 => Text(random, random.Next(14)),
            _ => text[..from] + Text(random, random.Next(4)) + text[to..] + padding,
        };
    }
}
