using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class BranchShapeLayoutTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.BranchShape);

    [Theory]
    [InlineData("class C { bool Run(int x, int y) { if (x > 1\n        || y > 1) return false; return true; } }", "return !(x > 1 || y > 1)")]
    [InlineData("class C { bool Run(string x) { if (x\n        .Trim()\n        .StartsWith('a')) return true; return false; } }", "return x.Trim().StartsWith('a')")]
    [InlineData("class C { int Run(bool a, bool b) => a\n        ? 5\n        : b\n            ? 6\n            : 7; }", "move b ? 6 : 7 into a method with a name")]
    [InlineData("class C { bool Run(int x, int y) { if (x > 1 // first\n        || y > 1) return true; return false; } }", "return x > 1 // first...")]
    public void Findings_ForCodeOverSeveralLines_WriteTheFixOnOne(string source, string fix)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Equal([fix], Probe.Findings(source).Select(static finding => finding.Fix));
    }
}
