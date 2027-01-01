namespace TerseSharp.E2ETests;

public sealed class UnfixedVerdictE2ETests
{
    private const string Misplaced = "src/Fixture.Trading/Elsewhere/Misplaced.cs";

    [Theory]
    [InlineData("ci")]
    [InlineData("style")]
    public async Task Cleanup_VerifyWithARuleWhoseFixerOffersNothing_FailsAsTheFormatCommandDoes(string fix)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken);

        await solution.CallAsync("write_text", new() { ["path"] = Misplaced, ["content"] = "namespace Fixture.Trading;\n\npublic static class Misplaced;\n" });

        var verdict = await solution.CallAsync("cleanup", new() { ["path"] = Misplaced, ["verify"] = true, ["fix"] = fix });

        Assert.Contains("UNFIXED IDE0130 x1", verdict, StringComparison.Ordinal);
        Assert.Contains("VERIFY_FAILED no file would change, but dotnet format --verify-no-changes fails", verdict, StringComparison.Ordinal);
    }
}
