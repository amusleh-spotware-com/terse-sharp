using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class StringEqualityRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.StringEquality);

    [Theory]
    [InlineData("bool Is(string name) => name == \"a\";", "==", "string.Equals(name, \"a\", StringComparison.Ordinal) - the same answer, == is already ordinal")]
    [InlineData("bool Is(string a, string? b) => a != b;", "!=", "!string.Equals(a, b, StringComparison.Ordinal) - the same answer, != is already ordinal")]
    [InlineData("bool Is(string a, string b) => a.Equals(b);", "Equals", "a.Equals(b, StringComparison.Ordinal) - the same answer, Equals is already ordinal")]
    [InlineData("bool Is(string a, string b) => string.Equals(a, b);", "Equals", "string.Equals(a, b, StringComparison.Ordinal) - the same answer, Equals is already ordinal")]
    [InlineData("bool? Is(string? a, string b) => a?.Equals(b);", "Equals", ".Equals(b, StringComparison.Ordinal) - the same answer, Equals is already ordinal")]
    [InlineData("int Is(List<string> names, string b) => names.Count(name => name == b);", "==", "string.Equals(name, b, StringComparison.Ordinal) - the same answer, == is already ordinal")]
    [InlineData("bool Is(string a) => a == nameof(Sample);", "==", "string.Equals(a, nameof(Sample), StringComparison.Ordinal) - the same answer, == is already ordinal")]
    public void Findings_ForAComparisonThatNamesNoRule_ReportsItWithTheExplicitCall(string member, string comparer, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal("compares strings with " + comparer + " and no StringComparison", finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Theory]
    [InlineData("bool Is(string a, string b) => a.ToLower() == b.ToLower();")]
    [InlineData("bool Is(string a, string b) => a.ToUpper().Equals(b.ToUpper());")]
    public void Findings_ForAComparisonOfFoldedText_OffersTheComparisonThatIgnoresCase(string member) =>
        Assert.Equal("string.Equals(a, b, StringComparison.OrdinalIgnoreCase) - the result can differ from the culture's casing", Assert.Single(Probe.Findings(Class(member))).Fix);

    [Theory]
    [InlineData("bool Is(string? a) => a == null;")]
    [InlineData("bool Is(string? a) => null != a;")]
    [InlineData("const string? None = null; bool Is(string? a) => a == None;")]
    [InlineData("bool Is(string? a) => a == default;")]
    [InlineData("bool Is(string a) => a.Equals(null);")]
    [InlineData("bool Is(string a) => a == \"\";")]
    [InlineData("bool Is(string a) => a != string.Empty;")]
    [InlineData("bool Is(string a) => string.Equals(a, String.Empty);")]
    public void Findings_ForATestAgainstNullOrTheEmptyString_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("const string Left = \"a\"; bool Is() => Left == \"b\";")]
    [InlineData("bool Is(string a) => a is \"x\" or \"y\";")]
    [InlineData("int Is(string a) => a switch { \"x\" => 1, _ => 2 };")]
    [InlineData("int Is(string a) { switch (a) { case \"x\": return 1; default: return 2; } }")]
    public void Findings_ForTwoConstantsAPatternOrASwitch_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("Expression<Func<string, bool>> Is() => name => name == \"a\";")]
    [InlineData("IQueryable<string> Is(IQueryable<string> names, string b) => names.Where(name => name.Equals(b));")]
    [InlineData("IQueryable<string> Is(IQueryable<string> names) => from name in names where name == \"a\" select name;")]
    public void Findings_InsideAnExpressionTreeOrAQuery_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Is(string a, string b) => a.Equals(b, StringComparison.Ordinal);")]
    [InlineData("bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);")]
    [InlineData("bool Is(string a, string b) => StringComparer.Ordinal.Equals(a, b);")]
    [InlineData("bool Is(string a, string b) => EqualityComparer<string>.Default.Equals(a, b);")]
    public void Findings_ForACallThatNamesItsRule_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Is(int a, int b) => a == b;")]
    [InlineData("bool Is(string a) => a[0] == 'x';")]
    [InlineData("bool Is(object a, string b) => a.Equals(b);")]
    [InlineData("bool Is(string a, object b) => a.Equals(b);")]
    [InlineData("bool Is(string a, string b) => object.Equals(a, b);")]
    [InlineData("bool Is(string a, string b) => (object)a == (object)b;")]
    [InlineData("bool Is(string a, string b) => ReferenceEquals(a, b);")]
    [InlineData("bool Is(Type a) => a == typeof(string);")]
    [InlineData("bool Equals(string a, int b) => a.Length == b; bool Is(string a) => Equals(a, 1);")]
    public void Findings_ForAComparisonOfSomethingElse_IsSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_WithAnotherComparisonInThePolicy_OffersItAndSaysTheAnswerCanDiffer()
    {
        var probe = Probe with { Policy = """{"policy":{"rules":{"stringEquality":{"comparison":"OrdinalIgnoreCase"}}}}""" };

        Assert.Equal(
            ["string.Equals(a, b, StringComparison.OrdinalIgnoreCase) - == is ordinal, so the answer can differ"],
            probe.Findings(Class("bool Is(string a, string b) => a == b;")).Select(static finding => finding.Fix));
    }

    [Fact]
    public void Judge_WithAComparisonThatDoesNotExist_KeepsOrdinalAndSaysSo()
    {
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{"rules":{"stringEquality":{"comparison":"Loose"}}}}"""), null);

        var hit = Assert.Single(StringEqualityRule.Rules[0].Judge(SyntaxFactory.ParseExpression("a == b"), context));

        Assert.Equal("string.Equals(a, b, StringComparison.Ordinal) - the same answer, == is already ordinal", hit.Fix);
        Assert.Equal(["stringEquality.comparison 'Loose' is not a StringComparison - Ordinal is used"], context.Notes.Keys);
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; class Sample { " + member + " }";
}
