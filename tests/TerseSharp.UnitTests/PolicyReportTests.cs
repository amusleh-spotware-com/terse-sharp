using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyReportTests
{
    [Fact]
    public void Lines_ForOneRuleInOneFile_AnswersOneLineCarryingEveryPositionAndTheFixOnce()
    {
        var verdict = Warned(Finding(3, "Use.First"), Finding(9, "Use.Second"));

        Assert.Equal(
            [
                "WARNING policy  TERSE105  src/Use.cs  x2  3 Use.First method name 'A' is 1 characters exceeds a minimum of 3 | 9 Use.Second method name 'A' is 1 characters exceeds a minimum of 3",
                "  fix: " + PolicyRules.Of(PolicyRule.MethodNameLength).Remedy,
            ],
            verdict.Lines(dryRun: false));
    }

    [Fact]
    public void Lines_ForOneFinding_KeepsTheLineItAlwaysHad() =>
        Assert.Equal("WARNING policy  TERSE105  src/Use.cs:3  Use.First  method name 'A' is 1 characters exceeds a minimum of 3", Warned(Finding(3, "Use.First")).Lines(dryRun: false).First());

    [Fact]
    public void Lines_PastTheCap_CountsWhatItDidNotPrint()
    {
        var lines = Warned([.. Enumerable.Range(1, 14).Select(index => Finding(1, "Use.First") with { Path = "src/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".cs" })]).Lines(dryRun: false).ToArray();

        Assert.Equal(12, lines.Count(static line => line.StartsWith("WARNING policy  TERSE105", StringComparison.Ordinal)));
        Assert.Equal("WARNING policy  2 more under 1 rule(s) not shown - analyze changed=true lists them", lines[^1]);
    }

    [Fact]
    public void Lines_ForTheSamePositionFoundInTwoTargets_PrintsItOnce() =>
        Assert.StartsWith("WARNING policy  TERSE105  src/Use.cs:3", Warned(Finding(3, "Use.First"), Finding(3, "Use.First")).Lines(dryRun: false).First(), StringComparison.Ordinal);

    private static PolicyVerdict Warned(params PolicyFinding[] findings) => PolicyVerdict.Clean with { Warned = [.. findings] };

    private static PolicyFinding Finding(int line, string declaration) =>
        new(PolicyRule.MethodNameLength, PolicyAction.Warn, "src/Use.cs", line, 5, declaration, "method name 'A' is 1 characters", "a minimum of 3");
}
