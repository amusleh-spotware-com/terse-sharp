using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class SuppressionsRuleTests
{
    private const string Usings = "using System.Diagnostics.CodeAnalysis;\n";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.Suppressions);

    [Theory]
    [InlineData("#pragma warning disable CS0168\nclass C { }", "disables CS0168 with a pragma", "fix CS0168 and delete the line")]
    [InlineData("#pragma warning disable 168, CA1822 // noisy\nclass C { }", "disables CS0168, CA1822 with a pragma", "fix CS0168, CA1822 and delete the line")]
    [InlineData("#pragma warning disable CA1822\nclass C { }\n#pragma warning restore CA1822", "disables CA1822 with a pragma", "fix CA1822 and delete the line, or put [SuppressMessage] with a Justification on the one member")]
    [InlineData("class C { }\n#pragma warning disable\n", "disables every warning with a pragma", "delete the line and fix what the build then reports")]
    [InlineData("#nullable disable\nclass C { }", "turns nullable checks off with #nullable disable", "delete the line and fix the warnings it hides")]
    [InlineData("#nullable disable warnings\nclass C { }", "turns nullable checks off with #nullable disable warnings", "delete the line and fix the warnings it hides")]
    public void Findings_ForASilencingDirective_NamesWhatItHides(string source, string measured, string fix) => AssertFound(source, measured, fix);

    [Theory]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822:Mark members as static\")] class C { }", "suppresses CA1822 without a Justification", "fix CA1822, or add Justification = \"...\" that says why it does not apply here")]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822\", Justification = \" \")] class C { }", "suppresses CA1822 without a Justification", "fix CA1822, or add Justification = \"...\" that says why it does not apply here")]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822\", Justification = \"<Pending>\")] class C { }", "suppresses CA1822 without a Justification", "fix CA1822, or add Justification = \"...\" that says why it does not apply here")]
    [InlineData("[assembly: SuppressMessageAttribute(\"Performance\", Names.Id, Scope = \"module\")] class Names { public const string Id = \"CA1822\"; }", "suppresses a finding without a Justification", "fix what it hides, or add Justification = \"...\" that says why it does not apply here")]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822\", Justification = Names.Why)] class Names { public const string Why = \"\"; }", "suppresses CA1822 without a Justification", "fix CA1822, or add Justification = \"...\" that says why it does not apply here")]
    public void Findings_ForAnUnexplainedSuppressMessage_AsksForTheReason(string source, string measured, string fix) => AssertFound(Usings + source, measured, fix);

    [Theory]
    [InlineData("#pragma warning restore CS0168\nclass C { }")]
    [InlineData("#pragma warning enable CS0168\nclass C { }")]
    [InlineData("#pragma checksum \"a.cs\" \"{406EA660-64CF-4C82-B6F0-42D48172A799}\" \"00\"\nclass C { }")]
    [InlineData("#if SLOW\n#pragma warning disable CS0168\n#nullable disable\n#endif\nclass C { }")]
    [InlineData("#nullable enable\nclass C { }\n#nullable restore\n")]
    [InlineData("class C { const string Text = \"#pragma warning disable CS0168\"; }")]
    public void Findings_ForADirectiveThatSilencesNothing_StaysSilent(string source) => AssertSilent(source);

    [Theory]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822\", Justification = \"The host calls it by name.\")] class C { }")]
    [InlineData("[SuppressMessage(\"Performance\", \"CA1822\", Justification = Names.Why)] class Names { public const string Why = \"The host calls it by name.\"; }")]
    [InlineData("class C { [Own.SuppressMessage] void Run() { } } class Own { public sealed class SuppressMessageAttribute : System.Attribute { } }")]
    public void Findings_ForAnExplainedSuppressMessage_StaysSilent(string source) => AssertSilent(Usings + source);

    [Fact]
    public void Findings_ForAPragmaInAMethod_PointAtItsOwnLine()
    {
        var found = Assert.Single(Probe.Findings("class Sample\n{\n    void Run()\n    {\n#pragma warning disable CS0168\n        int unused;\n    }\n}\n"));

        Assert.Equal((5, "Sample.Run"), (found.Line, found.Declaration));
    }

    [Fact]
    public void Findings_ForNullableDisableWhereTheProjectHasItOff_StaysSilent()
    {
        var tree = CSharpSyntaxTree.ParseText("#nullable enable\nclass C { }\n#nullable disable\nclass D { }", cancellationToken: TestContext.Current.CancellationToken);
        var root = tree.GetRoot(TestContext.Current.CancellationToken);
        var off = CSharpCompilation.Create("off", [tree], options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), off.GetSemanticModel(tree));

        Assert.Empty(SilencingDirectives.NullableOff(root, context));
        Assert.Single(SilencingDirectives.NullableOff(root, context with { Model = null }));
    }

    private static void AssertFound(string source, string measured, string fix)
    {
        var found = Probe.Findings(source);

        Assert.Empty(Probe.Errors(source));
        Assert.Equal([(measured, fix)], found.Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }
}
