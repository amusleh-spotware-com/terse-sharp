using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class NullForgivingRuleTests
{
    private const string Reader = "class C { int Run(string? text) { return text!.Length; } }";

    private const string Usings = "using System; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.NullForgiving);

    [Theory]
    [InlineData(Reader, "asserts with ! that text is not null", "if (text is not { } value) return or throw, then use value")]
    [InlineData("class C { void Run() { Take(null!); } void Take(string text) { } }", "writes null! where null is not allowed", "declare the target nullable and test it where it is read")]
    [InlineData("class C { string Run() { string text = default!; return text; } }", "writes default! where null is not allowed", "declare the target nullable and test it where it is read")]
    [InlineData("class C { bool Run(out string text) { text = null!; return false; } }", "writes null! where null is not allowed", "mark text [MaybeNullWhen(false)] and assign default without the !")]
    [InlineData("class C { void Run(out string text) { text = null!; } }", "writes null! where null is not allowed", "declare the target nullable and test it where it is read")]
    [InlineData("class C { bool Run(Dictionary<string, string> all, out string text) => all.TryGetValue(\"a\", out text!); }", "writes text! where null is not allowed", "declare the target nullable and test it where it is read")]
    public void Findings_ForANullForgivingMark_AskForATest(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("class C { static string? Find() => null; string name = Find()!; string Run() => name; }", "asserts with ! that Find() is not null", "(Find() ?? throw new InvalidOperationException(\"...\"))")]
    [InlineData("class C { int Run(string? text) => text!.Length; }", "asserts with ! that text is not null", "(text ?? throw new InvalidOperationException(\"...\"))")]
    [InlineData("class C { Func<string?, int> Run() { return text => text!.Length; } }", "asserts with ! that text is not null", "(text ?? throw new InvalidOperationException(\"...\"))")]
    [InlineData("class C { int Run(int? size) => size!.Value; }", "asserts with ! that size is not null", "(size ?? throw new InvalidOperationException(\"...\")) in place of size!.Value")]
    public void Findings_WhereNoStatementFits_OfferAnExpression(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("class C { string[] Run(IEnumerable<string?> all) { return all.Where(text => text != null).ToArray()!; } }", "hides with ! that all.Where(text => text != null).ToArray() is of type string?[]", "make the type true, for a sequence with OfType<string>() instead of a Where that drops null")]
    [InlineData("class C { List<string> Run(IEnumerable<string?> all) { return all.ToList()!; } }", "hides with ! that all.ToList() is of type List<string?>", "make the type true, for a sequence with OfType<string>() instead of a Where that drops null")]
    [InlineData("class C { string?[]? Find() => null; int Run() { return Find()!.Length; } }", "asserts with ! that Find() is not null", "if (Find() is not { } value) return or throw, then use value")]
    public void Findings_ForAMarkThatHidesTheItemType_SayWhatItHides(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("class C { public string Name { get; set; } = null!; }")]
    [InlineData("class C { public string Name = default!; public string Other = default(string)!; }")]
    [InlineData("class C { public required string Name { get; set; } C Run() { return new() { Name = null! }; } }")]
    [InlineData("class C { public string? Name; Expression<Func<C, int>> Run() => item => item.Name!.Length; }")]
    [InlineData("class C { bool Run(bool ready, string? text) => !ready && text != null; }")]
    public void Findings_ForAnExemptMark_StaysSilent(string source)
    {
        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Empty(Probe.Measured(Usings + source));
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

    private static void AssertFound(string source, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(Usings + source));
        Assert.Equal([(measured, fix)], Probe.Findings(Usings + source).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }
}
