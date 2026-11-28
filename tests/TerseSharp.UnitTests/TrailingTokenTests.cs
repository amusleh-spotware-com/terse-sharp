using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class TrailingTokenTests
{
    [Theory]
    [InlineData("1 files changed\nretryWith=r2 applies this preview", "1 files changed\ncompilations=realized in 5ms\nretryWith=r2 applies this preview")]
    [InlineData("ERROR CompileRegression: x\nremedy: y\nretryWith=r7", "ERROR CompileRegression: x\nremedy: y\ncompilations=realized in 5ms\nretryWith=r7")]
    [InlineData("3 symbols", "3 symbols\ncompilations=realized in 5ms")]
    [InlineData("retryWith=r1 was never issued\nremedy: z", "retryWith=r1 was never issued\nremedy: z\ncompilations=realized in 5ms")]
    [InlineData("a\nretryWith=r1\nnext: gate", "a\nretryWith=r1\nnext: gate\ncompilations=realized in 5ms")]
    [InlineData("log\nretryWith=raw text a transcript carried", "log\nretryWith=raw text a transcript carried\ncompilations=realized in 5ms")]
    [InlineData("log\nretryWith=r12 and more", "log\nretryWith=r12 and more\ncompilations=realized in 5ms")]
    public void Appended_KeepsATrailingRetryTokenTheLastLineAndAppendsEverythingElse(string answer, string decorated) =>
        Assert.Equal(decorated, TrailingToken.Appended(answer, "compilations=realized in 5ms"));

    [Fact]
    public void Appended_StackedByEveryDecorator_LeavesTheTokenAloneOnTheLastLine()
    {
        var answer = TrailingToken.Appended(
            TrailingToken.Appended("2 files changed\nretryWith=r2 applies this preview", "compilations=realized in 501ms (once per load, not per call)"),
            "UPDATE terse 0.85.0 -> 0.86.0 is available - run: dotnet tool update -g TerseSharp");

        Assert.Equal("retryWith=r2 applies this preview", answer.Split('\n')[^1]);
        Assert.Contains("\ncompilations=realized in 501ms", answer, StringComparison.Ordinal);
        Assert.Contains("\nUPDATE terse", answer, StringComparison.Ordinal);
    }
}
