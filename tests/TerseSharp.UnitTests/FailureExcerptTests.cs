using System.Globalization;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class FailureExcerptTests
{
    private static string Huge(char fill) => "Assert.Equal() Failure\nExpected: START" + new string(fill, 40000) + "END\nActual:   other";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenderTest_ForFailuresThatPrintWholeRecords_StaysWithinAFewKilobytesPerFailure(bool verbose)
    {
        var report = Report([.. Enumerable.Range(0, 4).Select(index => new TestFailure("Ns.Parity" + index.ToString(CultureInfo.InvariantCulture), Huge((char)('a' + index)), "tests/Parity.cs:12", 5))]);

        var text = DotnetRunner.RenderTest(new ProcessRun(1, string.Empty, 1000), report, new TestRunRequest("App.slnx", null, false, false, 0, TimeSpan.FromSeconds(60), verbose), root: string.Empty);

        Assert.InRange(text.Length, 1000, 12000);
        Assert.Contains("Expected: START", text, StringComparison.Ordinal);
        Assert.Contains("characters cut)... ", text, StringComparison.Ordinal);
        Assert.Contains("END", text, StringComparison.Ordinal);
        Assert.Contains("Actual:   other", text, StringComparison.Ordinal);
        Assert.Contains("at tests/Parity.cs:12", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RenderTest_ForTwentyHugeFailures_BoundsTheWholeAnswerAndStillNamesEveryTest()
    {
        var report = Report([.. Enumerable.Range(0, 20).Select(index => new TestFailure("Ns.Parity" + index.ToString("00", CultureInfo.InvariantCulture), string.Join('\n', Enumerable.Range(0, 30).Select(line => index.ToString(CultureInfo.InvariantCulture) + "-" + line.ToString(CultureInfo.InvariantCulture) + new string('x', 1500))), null, 5))]);

        var text = DotnetRunner.RenderTest(new ProcessRun(1, string.Empty, 1000), report, new TestRunRequest("App.slnx", null, false, false, 0, TimeSpan.FromSeconds(60)), root: string.Empty);

        Assert.InRange(text.Length, 10000, 32000);
        Assert.All(report.Failures, failure => Assert.Contains("FAIL " + failure.Name, text, StringComparison.Ordinal));
        Assert.Contains("message withheld", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saved_WhenAMessageWasCut_WritesEveryFailureInFullToTheFileItNames()
    {
        var message = Huge('z');

        var path = await FailureExcerpt.SavedAsync([new("Ns.Parity", message, "tests/Parity.cs:12", 5)], 1, TestContext.Current.CancellationToken);

        try
        {
            var saved = await File.ReadAllTextAsync(Assert.IsType<string>(path), TestContext.Current.CancellationToken);

            Assert.Contains("FAIL Ns.Parity", saved, StringComparison.Ordinal);
            Assert.Contains(message, saved, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path!);
        }
    }

    [Fact]
    public async Task Saved_WhenNothingWasCut_WritesNoFile() =>
        Assert.Null(await FailureExcerpt.SavedAsync([new("Ns.Small", "Expected: 1\nActual: 2", null, 5)], 1, TestContext.Current.CancellationToken));

    private static TestRunReport Report(TestFailure[] failures) =>
        TestRunReport.Empty with { Failed = failures.Length, Total = failures.Length, Failures = [.. failures] };
}
