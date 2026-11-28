using System.Collections.Frozen;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyCountRuleTests
{
    private const string Entry = "\"ledger entry\"";

    [Fact]
    public void Inspect_ForAStringLiteralUsedThreeTimes_ReportsItNamingTheTextAndTheCount()
    {
        var finding = Assert.Single(Findings(PolicyRule.DuplicatedLiterals, Uses(Entry, 3)));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("TERSE115  Sample.cs:1  Sample  \"ledger entry\" 3 times reaches 3", finding.Render());
    }

    [Fact]
    public void Inspect_ForAStringLiteralUsedTwice_ReportsNothing() =>
        Assert.Empty(Findings(PolicyRule.DuplicatedLiterals, Uses(Entry, 2)));

    [Fact]
    public void Inspect_ForAFourCharacterLiteralUsedThreeTimes_ReportsNothingWhereAFiveCharacterOneIsReported()
    {
        Assert.Empty(Findings(PolicyRule.DuplicatedLiterals, Uses("\"abcd\"", 3)));
        Assert.Equal("\"abcde\" 3 times", Assert.Single(Findings(PolicyRule.DuplicatedLiterals, Uses("\"abcde\"", 3))).Measured);
    }

    [Fact]
    public void Inspect_ForALiteralRepeatedInAttributeArguments_CountsOnlyTheUsesOutsideThem()
    {
        var twice = "class Sample { [System.Obsolete(" + Entry + ")] string First() => " + Entry + "; [System.Obsolete(" + Entry + ")] string Second() => " + Entry + "; ";

        Assert.Empty(Findings(PolicyRule.DuplicatedLiterals, twice + "}"));
        Assert.Equal("\"ledger entry\" 3 times", Assert.Single(Findings(PolicyRule.DuplicatedLiterals, twice + "string Third() => " + Entry + "; }")).Measured);
    }

    [Fact]
    public void Inspect_ForALiteralSpreadOverANestedType_ReportsItOnceAgainstTheOutermostType()
    {
        var finding = Assert.Single(Findings(PolicyRule.DuplicatedLiterals, "class Outer { string A() => " + Entry + "; class Inner { string B() => " + Entry + "; string C() => " + Entry + "; } }"));

        Assert.Equal("Outer", finding.Declaration);
        Assert.Equal("\"ledger entry\" 3 times", finding.Measured);
    }

    [Fact]
    public void Inspect_ForAVerbatimLiteralSpanningALineBreak_DoesNotCountIt() =>
        Assert.Empty(Findings(PolicyRule.DuplicatedLiterals, Uses("@\"ledger\nentry\"", 3)));

    [Fact]
    public void Introduced_ForALiteralThatAlreadyReachedTheLimit_CountsANewLiteralButNotAFourthUse()
    {
        var before = Findings(PolicyRule.DuplicatedLiterals, Uses(Entry, 3));
        var worse = Findings(PolicyRule.DuplicatedLiterals, Uses(Entry, 4));
        var added = Findings(PolicyRule.DuplicatedLiterals, "class Sample { " + Members(Entry, 3, 0) + Members("\"total amount\"", 3, 3) + "}");

        Assert.Empty(PolicyGate.Introduced(before, worse));
        Assert.Equal("\"total amount\" 3 times", Assert.Single(PolicyGate.Introduced(before, added)).Measured);
    }

    [Fact]
    public void Inspect_ForATypeWithSixteenFields_ReportsFieldsPerType()
    {
        var finding = Assert.Single(Findings(PolicyRule.FieldsPerType, "class Sample { int " + Names("f", 16) + "; }"));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("Sample", finding.Declaration);
        Assert.Equal("16 fields", finding.Measured);
        Assert.Equal("15", finding.Allowed);
    }

    [Fact]
    public void Inspect_ForATypeWithFifteenFields_ReportsNothing() =>
        Assert.Empty(Findings(PolicyRule.FieldsPerType, "class Sample { int " + Names("f", 15) + "; }"));

    [Fact]
    public void Inspect_ForConstantsAndStaticReadonlyFields_DoesNotCountThemButCountsAPlainStaticOne()
    {
        var fifteen = "class Sample { int " + Names("f", 15) + "; const int Limit = 1; static readonly int Shared = 2; ";

        Assert.Empty(Findings(PolicyRule.FieldsPerType, fifteen + "}"));
        Assert.Equal("16 fields", Assert.Single(Findings(PolicyRule.FieldsPerType, fifteen + "static int counter; }")).Measured);
    }

    [Fact]
    public void Inspect_ForAMethodWithSixteenLocals_ReportsLocalsPerMethod()
    {
        var finding = Assert.Single(Findings(PolicyRule.LocalsPerMethod, "class Sample { void Run() { " + Locals(16) + "} }"));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal("Sample.Run", finding.Declaration);
        Assert.Equal("16 locals", finding.Measured);
        Assert.Equal("15", finding.Allowed);
    }

    [Fact]
    public void Inspect_ForAMethodWithFifteenLocals_ReportsNothing() =>
        Assert.Empty(Findings(PolicyRule.LocalsPerMethod, "class Sample { void Run() { " + Locals(15) + "} }"));

    [Fact]
    public void Inspect_ForLocalsOfEveryDeclarationForm_CountsEachNamedOne()
    {
        const string Source = """
            class Sample
            {
                void Run(int[] items, object value)
                {
                    var first = 1;
                    foreach (var item in items) { }
                    if (value is int number) { }
                    int.TryParse("1", out var parsed);
                    var (left, right) = (1, 2);
                    try { } catch (System.Exception failure) { }
                    try { } catch (System.Exception) { }
                }
            }
            """;

        var finding = Assert.Single(PolicyService.Inspect(Root(Source), "Sample.cs", Limited(PolicyRule.LocalsPerMethod, 6)));

        Assert.Equal("7 locals", finding.Measured);
    }

    [Fact]
    public void Inspect_ForLocalsInsideALambdaOrALocalFunction_DoesNotCountThem()
    {
        var source = "class Sample { void Run() { " + Locals(14) + "System.Func<int> make = () => { var inner = 1; return inner; }; int Helper() { var other = 2; return other; } } }";

        Assert.Empty(Findings(PolicyRule.LocalsPerMethod, source));
        Assert.Equal("15 locals", Assert.Single(PolicyService.Inspect(Root(source), "Sample.cs", Limited(PolicyRule.LocalsPerMethod, 14))).Measured);
    }

    [Fact]
    public void Inspect_ForATestMethodWithSixteenLocals_IsNotALocalsViolation() =>
        Assert.Empty(Findings(PolicyRule.LocalsPerMethod, "class SampleTests { [Fact] void Case() { " + Locals(16) + "} }"));

    [Fact]
    public void Parse_WithAnEmptyPolicySection_WarnsOnTheThreeCountRulesAtTheirPublishedDefaults()
    {
        var options = PolicySettings.Parse("""{"policy":{}}""");

        Assert.Equal(new PolicyLimit(PolicyAction.Warn, 3), options.Limit(PolicyRule.DuplicatedLiterals));
        Assert.Equal(new PolicyLimit(PolicyAction.Warn, 15), options.Limit(PolicyRule.FieldsPerType));
        Assert.Equal(new PolicyLimit(PolicyAction.Warn, 15), options.Limit(PolicyRule.LocalsPerMethod));
        HashSet<string> counted = ["TERSE115", "TERSE116", "TERSE117"];

        Assert.Subset(options.EnforcedIds().ToHashSet(), counted);
    }

    [Fact]
    public void Inspect_WithNoCheckedInPolicy_LeavesTheCountRulesOffWhereTheDefaultsReportAllThree()
    {
        var root = Root("class Sample { int " + Names("f", 16) + "; void Run() { " + Locals(16) + "} " + Members(Entry, 3, 0) + "}");
        PolicyRule[] counted = [PolicyRule.DuplicatedLiterals, PolicyRule.FieldsPerType, PolicyRule.LocalsPerMethod];

        Assert.DoesNotContain(PolicyService.Inspect(root, "Sample.cs", PolicyOptions.Off.Effective), finding => counted.Contains(finding.Rule));
        Assert.All(counted, rule => Assert.Contains(PolicyService.Inspect(root, "Sample.cs", PolicyOptions.Defaults), finding => finding.Rule == rule));
    }

    private static IReadOnlyList<PolicyFinding> Findings(PolicyRule rule, string source) =>
        PolicyService.Inspect(Root(source), "Sample.cs", Limited(rule, PolicyRules.Of(rule).Default));

    private static SyntaxNode Root(string source) => CSharpSyntaxTree.ParseText(source).GetRoot();

    private static PolicyOptions Limited(PolicyRule rule, int limit) => PolicyOptions.Defaults with
    {
        Rules = PolicyRules.All.ToFrozenDictionary(
            info => info.Rule,
            info => new PolicyLimit(info.Rule == rule ? info.Action : PolicyAction.Off, info.Rule == rule ? limit : info.Default)),
    };

    private static string Uses(string literal, int count) => "class Sample { " + Members(literal, count, 0) + "}";

    private static string Members(string literal, int count, int start) =>
        string.Concat(Enumerable.Range(start, count).Select(index => string.Create(CultureInfo.InvariantCulture, $"string Text{index}() => {literal}; ")));

    private static string Names(string prefix, int count) =>
        string.Join(", ", Enumerable.Range(0, count).Select(index => string.Create(CultureInfo.InvariantCulture, $"{prefix}{index}")));

    private static string Locals(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(index => string.Create(CultureInfo.InvariantCulture, $"var a{index} = {index}; ")));

    [Fact]
    public void Inspect_ForALongRepeatedLiteral_ClipsTheTextItEchoes()
    {
        var literal = "\"" + new string('x', 80) + "\"";

        Assert.Equal("\"" + new string('x', 57) + "...\" 3 times", Assert.Single(Findings(PolicyRule.DuplicatedLiterals, Uses(literal, 3))).Measured);
    }
}
