using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class NullForgivingRuleTests
{
    private const string Reader = "class C { int Run(string? text) { return text!.Length; } }";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.NullForgiving);

    [Theory]
    [InlineData(Reader, "asserts with ! that text is not null", "if (text is not { } value) return or throw, then use value")]
    [InlineData("class C { void Run() { Take(null!); } void Take(string text) { } }", "writes null! where null is not allowed", "declare the target nullable and test it where it is read")]
    [InlineData("class C { string Run() { string text = default!; return text; } }", "writes default! where null is not allowed", "declare the target nullable and test it where it is read")]
    [InlineData("class C { static string? Find() => null; string name = Find()!; string Run() => name; }", "asserts with ! that Find() is not null", "if (Find() is not { } value) return or throw, then use value")]
    public void Findings_ForANullForgivingMark_AskForATest(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Equal([(measured, fix)], Probe.Findings(source).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    [Theory]
    [InlineData("class C { public string Name { get; set; } = null!; }")]
    [InlineData("class C { public string Name = default!; public string Other = default(string)!; }")]
    [InlineData("using System; using System.Linq.Expressions; class C { public string? Name; Expression<Func<C, int>> Run() => item => item.Name!.Length; }")]
    [InlineData("class C { bool Run(bool ready, string? text) => !ready && text != null; }")]
    public void Findings_ForAnExemptMark_StaysSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    [Fact]
    public void Findings_BeforeNegatedPatterns_OfferTheOlderTest() =>
        Assert.Equal(["if (!(text is { } value)) return or throw, then use value"], (Probe with { Language = LanguageVersion.CSharp8 }).Findings(Reader).Select(static finding => finding.Fix));

    [Fact]
    public void Judge_InATestProject_LeavesTheMarkAlone()
    {
        using var workspace = new AdhocWorkspace();
        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var mark = CSharpSyntaxTree.ParseText(Reader, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<PostfixUnaryExpressionSyntax>().Single();
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);

        Assert.Single(NullForgivingShape.Judge(mark, context));
        Assert.Empty(NullForgivingShape.Judge(mark, context with { Project = tests }));
    }
}
