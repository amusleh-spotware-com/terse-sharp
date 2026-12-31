using TerseSharp.Core;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class PolicyLinesTests
{
    private static readonly PolicyFinding Comment = new(PolicyRule.Comments, PolicyAction.Warn, "src/A.cs", 3, 5, "A.Go", "has a comment", string.Empty, string.Empty);
    private static readonly PolicyFinding Injection = new(PolicyRule.SecurityBasics, PolicyAction.Reject, "src/B.cs", 7, 1, "B.Pay", "4 operands", "3");

    [Fact]
    public void Read_OfWarningsTheServerPrints_ReturnsEveryRuleWithItsCount()
    {
        var answer = new PolicyVerdict([], [Comment, Comment with { Line = 9 }, Injection], true, false).Prefixed(dryRun: false, "src/A.cs  changedLines=2");

        Assert.Equal(
            [
                new RuleFinding(Comment.Id, FindingVerdict.Warned, 2, "src/A.cs", "3 A.Go has a comment | 9 A.Go has a comment"),
                new RuleFinding(Injection.Id, FindingVerdict.Warned, 1, "src/B.cs:7", "B.Pay  4 operands exceeds 3"),
            ],
            PolicyLines.Read(answer));
    }

    [Fact]
    public void Read_OfARejection_ReturnsWhatWasRejectedAndNotTheAdvice() => Assert.Equal(
        [new RuleFinding(Injection.Id, FindingVerdict.Rejected, 1, "src/B.cs:7", "B.Pay  4 operands exceeds 3")],
        PolicyLines.Read(Errors.PolicyViolation(new([Injection], [], false, false)).Render()));

    [Fact]
    public void Read_OfMoreFindingsThanTheServerPrints_CountsTheOnesItLeftOut()
    {
        PolicyFinding[] many = [.. Enumerable.Range(1, 15).Select(static file => Comment with { Path = $"src/A{file}.cs" }), Comment with { Path = "src/A15.cs", Line = 9 }];
        var findings = PolicyLines.Read(new PolicyVerdict([], [.. many], true, false).Prefixed(dryRun: false, "ok"));

        Assert.Equal(16, findings.Sum(static finding => finding.Count));
        Assert.Equal(("not named", FindingVerdict.Warned, 4), (findings[^1].Id, findings[^1].Verdict, findings[^1].Count));
    }

    [Fact]
    public void Read_OfAnOverride_SaysSo() => Assert.Equal(
        [FindingVerdict.Overridden],
        PolicyLines.Read(new PolicyVerdict([Injection], [], true, true).Prefixed(dryRun: false, "ok")).Select(static finding => finding.Verdict));

    [Theory]
    [InlineData("")]
    [InlineData("src/A.cs  changedLines=2")]
    [InlineData("WARNING policy  some more under 3 rule(s) not shown")]
    [InlineData("12 more under 3 rule(s) not shown")]
    [InlineData("ERROR CompileRegression: the edit introduced compile errors and was rolled back:\nCS0103  src/A.cs:3  A.Go  x")]
    [InlineData("TERSE112  src/A.cs:3  A.Go  has a comment")]
    public void Read_OfAnythingElse_IsEmpty(string answer) => Assert.Empty(PolicyLines.Read(answer));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Read_OfAGateAnswer_CountsNoEdit_FoldedOrNot(bool verbose)
    {
        var advised = Injection with { Fix = "pass it in" };
        var gate = new GateFindings([advised.Diagnostic(), (advised with { Line = 9 }).Diagnostic()], 0);

        Assert.Empty(PolicyLines.Read("FAILED  analyzed=1 fixed=0 remaining=2\n" + string.Join('\n', gate.Lines(verbose))));
    }

    [Fact]
    public void Read_OfABatchThatLandedInPart_ReturnsWhatPolicyRefused_AndNothingAfterAnotherRefusal()
    {
        var error = Errors.PolicyViolation(new([Injection], [], false, false));
        var answer = $"a.resx  changedLines=1\nREFUSED files[1] b.resx: PolicyViolation - {error.Message}; remedy: {error.Remedy}\nREFUSED c.resx: InvalidArgument - x\n{Comment.Id}  src/A.cs:3  A.Go  has a comment\nREFUSED d.g.cs: PolicyViolation - nothing was written: TERSE173  d.g.cs:1  <file>  run the generator; remedy: y";

        Assert.Equal(
            [
                new RuleFinding(Injection.Id, FindingVerdict.Rejected, 1, "src/B.cs:7", "B.Pay  4 operands exceeds 3"),
                new RuleFinding("TERSE173", FindingVerdict.Rejected, 1, "d.g.cs:1", "<file>  run the generator"),
            ],
            PolicyLines.Read(answer));
    }

    [Fact]
    public void Read_OfAProtectedFile_NamesTheRuleAfterTheRefusal() => Assert.Equal(
        [new RuleFinding("TERSE173", FindingVerdict.Rejected, 1, "src/A.g.cs:1", "<file>  run the generator")],
        PolicyLines.Read("ERROR PolicyViolation: nothing was written: TERSE173  src/A.g.cs:1  <file>  run the generator\nremedy: x"));
}
