using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class RepeatedLineFoldTests
{
    private const string Guard = "Measured over one week, the shell text tools cost 2 369 Bash calls that a terse tool answers";
    private const string Remedy = "Use read_text or search_text instead, both answer from the loaded workspace in one call";

    [Fact]
    public void RenderTest_ForFailuresRepeatingALongMessageLine_PrintsItOnceAndKeepsEachExpectedValueAndFrame()
    {
        var text = Render(verbose: false);

        Assert.Single(Lines(text), line => line.Contains(Guard, StringComparison.Ordinal));
        Assert.Single(Lines(text), line => line.Contains(Remedy, StringComparison.Ordinal));
        Assert.Contains("(2 lines same as failure #1)", text, StringComparison.Ordinal);
        Assert.Contains("(same as failure #1)", text, StringComparison.Ordinal);
        Assert.Contains("Expected: 3", text, StringComparison.Ordinal);
        Assert.Contains("Expected: 5", text, StringComparison.Ordinal);
        Assert.Contains("Actual:   6", text, StringComparison.Ordinal);
        Assert.Contains("Expected: 7", text, StringComparison.Ordinal);
        Assert.Contains("at Ns/B.cs:12", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderTest_WithVerbose_PrintsEveryRepeatedLineInFull()
    {
        var text = Render(verbose: true);

        Assert.Equal(3, Lines(text).Count(line => line.Contains(Guard, StringComparison.Ordinal)));
        Assert.Equal(2, Lines(text).Count(line => line.Contains(Remedy, StringComparison.Ordinal)));
        Assert.DoesNotContain("same as failure #", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Fold_ForALineAnEarlierFailurePrinted_ReplacesOnlyTheLongOneAndKeepsComparedValues()
    {
        var fold = new RepeatedLineFold();
        var expected = "Expected: " + new string('x', 70);
        string[] message = [new string('y', 59), new string('z', 60), expected];
        string[] want = [new string('y', 59), "(same as failure #1)", expected];

        string[] first = [.. fold.Fold(message, 1)];
        string[] second = [.. fold.Fold(message, 2)];

        Assert.Equal(message, first);
        Assert.Equal(want, second);
    }

    [Fact]
    public void Fold_ForALongLineRepeatedInsideOneFailure_KeepsBothCopies()
    {
        var fold = new RepeatedLineFold();
        string[] message = [Guard, Guard];

        string[] folded = [.. fold.Fold(message, 1)];

        Assert.Equal(message, folded);
    }

    private static string Render(bool verbose) =>
        DotnetRunner.RenderTest(
            new ProcessRun(1, string.Empty, 3000),
            new TestRunReport(0, 3, 0, 3, 120,
            [
                new("Ns.A.Fails", Guard + "\n" + Remedy + "\nExpected: 3\nActual:   4", null, 10),
                new("Ns.B.AlsoFails", Guard + "\n" + Remedy + "\nExpected: 5\nActual:   6", "Ns/B.cs:12", 12),
                new("Ns.C.FailsToo", Guard + "\nExpected: 7\nActual:   8", null, 14),
            ], []),
            new TestRunRequest("sln", null, false, false, 0, TimeSpan.FromSeconds(600), Verbose: verbose),
            "C:/repo");

    private static string[] Lines(string text) => text.Split('\n');
}
