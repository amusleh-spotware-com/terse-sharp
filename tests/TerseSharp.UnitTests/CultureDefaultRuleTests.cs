using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CultureDefaultRuleTests
{
    private const string OlderFramework = """
        namespace System
        {
            public class Object { }
            public abstract class ValueType { }
            public abstract class Enum : ValueType { }
            public abstract class Attribute { }
            public struct Void { }
            public struct Boolean { }
            public struct Int32 { }
            public enum StringComparison { OrdinalIgnoreCase }
            public struct Char { public static char ToLower(char value) => value; }
            public sealed class String
            {
                public string ToLower() => this;
                public bool Contains(string value) => true;
            }
        }
        """;

    private static readonly CodeRuleProbe Probe = new(PolicyRule.CultureDefault);

    [Theory]
    [InlineData("bool Is(string a) => a.StartsWith(\"x\");", "StartsWith", "a.StartsWith(\"x\", StringComparison.Ordinal)")]
    [InlineData("bool? Is(string? a, string b) => a?.EndsWith(b);", "EndsWith", ".EndsWith(b, StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b) => a.IndexOf(b, 1);", "IndexOf", "a.IndexOf(b, 1, StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b) => a.LastIndexOf(b);", "LastIndexOf", "a.LastIndexOf(b, StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b) => string.Compare(a, b);", "Compare", "string.Compare(a, b, StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b) => string.Compare(a, b, true);", "Compare", "string.Compare(a, b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("int Is(string a, string b) => string.Compare(a, b, false);", "Compare", "string.Compare(a, b, StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b, bool loose) => string.Compare(a, b, loose);", "Compare", "string.Compare(a, b, loose ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)")]
    [InlineData("int Is(string a, string b) => a.CompareTo(b);", "CompareTo", "string.Compare(a, b, StringComparison.Ordinal)")]
    public void Findings_ForACallThatTakesTheCulture_NamesItAndTheExplicitCall(string member, string method, string fix) =>
        AssertFound(member, method + " takes its comparison from the current culture", fix);

    [Theory]
    [InlineData("object Make(string[] names) => names.OrderBy(name => name);", "OrderBy", "names.OrderBy(name => name, StringComparer.Ordinal)")]
    [InlineData("object Make(string[] names) => names.OrderBy(name => name.Length).ThenByDescending(name => name);", "ThenByDescending", "names.OrderBy(name => name.Length).ThenByDescending(name => name, StringComparer.Ordinal)")]
    [InlineData("object Make(string[] names) => names\n.Skip(1)\n.OrderByDescending(name => name);", "OrderByDescending", "OrderByDescending(name => name, StringComparer.Ordinal)")]
    [InlineData("object Make(string[] names) => names.Order();", "Order", "names.Order(StringComparer.Ordinal)")]
    [InlineData("void Make(List<string> names) => names.Sort();", "Sort", "names.Sort(StringComparer.Ordinal)")]
    [InlineData("object Make() => new SortedSet<string>();", "SortedSet", "new SortedSet<string>(StringComparer.Ordinal)")]
    [InlineData("object Make(string[] names) => new SortedSet<string>(names);", "SortedSet", "new SortedSet<string>(names, StringComparer.Ordinal)")]
    [InlineData("SortedDictionary<string, int> Make() => new();", "SortedDictionary", "new(StringComparer.Ordinal)")]
    [InlineData("object Make() => new SortedList<string, int> { [\"a\"] = 1 };", "SortedList", "new SortedList<string, int>(StringComparer.Ordinal)")]
    [InlineData("SortedSet<string>? Make(string a) => [a];", "SortedSet", "[with(StringComparer.Ordinal), a]")]
    public void Findings_ForTextSortedWithoutAComparer_OffersTheComparer(string member, string sorter, string fix) =>
        AssertFound(member, sorter + " sorts text by the current culture", fix + " - write StringComparer.CurrentCulture for an order a person reads");

    [Fact]
    public void Findings_ForACollectionExpressionBeforeCollectionArguments_OffersTheConstructor()
    {
        var probe = Probe with { Language = LanguageVersion.CSharp12 };
        var source = Class("SortedSet<string>? Make() => [];");

        Assert.Empty(probe.Errors(source));
        Assert.Equal(
            "new SortedSet<string>(StringComparer.Ordinal) - write StringComparer.CurrentCulture for an order a person reads",
            Assert.Single(probe.Findings(source)).Fix);
    }

    [Theory]
    [InlineData("bool Is(string a, string b) => a.ToLower() == b.ToLower();", "ToLower", "string.Equals(a, b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(string a) => \"ABC\" != (a.ToUpper());", "ToUpper", "!string.Equals(\"ABC\", a, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(string? a, string? b) => a?.ToLower() == b?.ToLower();", "ToLower", "string.Equals(a, b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(string a, string b) => a.ToLower().Equals(b.ToLower());", "ToLower", "string.Equals(a, b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(string a, string b) => a.ToLower().Contains(b.ToLower());", "ToLower", "a.Contains(b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(string a) => a.ToLower().StartsWith(\"x1\");", "ToLower", "a.StartsWith(\"x1\", StringComparison.OrdinalIgnoreCase)")]
    [InlineData("int Is(string a, string b) => string.Compare(a.ToUpper(), b.ToUpper());", "ToUpper", "string.Compare(a, b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(char a, char b) => char.ToLower(a) == char.ToLower(b);", "char.ToLower", "a.Equals(b, StringComparison.OrdinalIgnoreCase)")]
    [InlineData("bool Is(int a) => char.ToUpper((char)a) != 'X';", "char.ToUpper", "!((char)a).Equals('X', StringComparison.OrdinalIgnoreCase)")]
    public void Findings_ForFoldedTextThatIsCompared_OffersOrdinalIgnoreCaseWithTheNote(string member, string fold, string fix) =>
        AssertFound(member, "compares " + fold + " results, which follow the current culture", fix + " - the result can differ from the culture's casing");

    [Theory]
    [InlineData("bool Is(char a, char b) => char.ToLower(a) == char.ToLower(b);", "char.ToLowerInvariant(a) == char.ToLowerInvariant(b)")]
    [InlineData("bool Is(char a) => char.ToLower(a) != 'x';", "char.ToLowerInvariant(a) != 'x'")]
    [InlineData("bool Is(string a, string b) => a.ToLower().Contains(b.ToLower());", "(a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0)")]
    public void Findings_OnAFrameworkWithoutTheOverload_OffersTheFormThatExists(string member, string fix)
    {
        var probe = Probe with { References = [], Others = [OlderFramework] };

        Assert.Equal(fix + " - the result can differ from the culture's casing", Assert.Single(probe.Findings("class Sample { " + member + " }")).Fix);
    }

    [Theory]
    [InlineData("bool Is(string a) => a.StartsWith(\"x\", StringComparison.CurrentCulture);")]
    [InlineData("bool Is(string a) => a.StartsWith(\"x\", false, CultureInfo.InvariantCulture);")]
    [InlineData("int Is(string a, string b) => string.Compare(a, b, true, CultureInfo.CurrentCulture);")]
    [InlineData("int Is(string a, string b) => string.CompareOrdinal(a, b);")]
    [InlineData("object Make(string[] names) => names.OrderBy(name => name, StringComparer.CurrentCulture);")]
    [InlineData("void Make(List<string> names) => names.Sort(StringComparer.Ordinal);")]
    [InlineData("void Make(List<string> names) => names.Sort((a, b) => a.Length - b.Length);")]
    [InlineData("object Make(string[] names) => new SortedSet<string>(names, StringComparer.Ordinal);")]
    [InlineData("SortedSet<string> Make() => [with(StringComparer.Ordinal)];")]
    [InlineData("bool Is(string a, CultureInfo culture) => a.ToLower(culture) == \"x\";")]
    [InlineData("bool Is(char a, CultureInfo culture) => char.ToLower(a, culture) == 'x';")]
    public void Findings_ForACallThatNamesItsRule_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Is(string a) => a.Contains(\"x\");")]
    [InlineData("bool Is(string a) => a.StartsWith('x');")]
    [InlineData("int Is(string a) => a.IndexOf('x');")]
    [InlineData("int Is(string a) => a.IndexOf(\"\");")]
    [InlineData("int Is(List<string> names) => names.IndexOf(\"x\");")]
    [InlineData("bool Is(ReadOnlySpan<char> a) => a.StartsWith(\"x\");")]
    [InlineData("int Is(int a, int b) => a.CompareTo(b);")]
    [InlineData("object Make() => new Dictionary<string, int>();")]
    [InlineData("HashSet<string> Make() => [];")]
    public void Findings_ForACallThatIsAlreadyOrdinal_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("object Make(string[] names) => names.OrderBy(name => name.Length);")]
    [InlineData("void Make(List<int> numbers) => numbers.Sort();")]
    [InlineData("object Make() => new SortedSet<int>();")]
    [InlineData("object Make() => new SortedDictionary<int, string>();")]
    public void Findings_ForASortOfSomethingElse_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Is(string a, string b) => a.ToLower() == b;")]
    [InlineData("bool Is(string a) => a.ToLower() == \"Abc\";")]
    [InlineData("bool Is(string a) => a.ToLower() == \"\";")]
    [InlineData("bool Is(string a, string b) => a.ToLower() == b.ToUpper();")]
    [InlineData("bool Is(string a, string b) => a.ToLowerInvariant() == b.ToLowerInvariant();")]
    [InlineData("bool Is(HashSet<string> names, string a) => names.Contains(a.ToLower());")]
    [InlineData("string Make(string a) => a.ToLower();")]
    public void Findings_ForAFoldThatIsNoCaseInsensitiveComparison_IsSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("Expression<Func<string, bool>> Is() => name => name.StartsWith(\"x\");")]
    [InlineData("Expression<Func<string, bool>> Is() => name => name.ToLower() == \"x\";")]
    [InlineData("Expression<Func<string, bool>> Is() => name => name.ToLower().Contains(\"x\");")]
    [InlineData("Expression<Func<List<string>, object>> Make() => names => names.OrderBy(name => name);")]
    [InlineData("object Make(IQueryable<string> names) => names.OrderBy(name => name);")]
    [InlineData("object Make(IQueryable<string> names) => from name in names where name.EndsWith(\"x\") select name;")]
    public void Findings_InsideAnExpressionTreeOrAQuery_IsSilent(string member) => AssertSilent(member);

    private static void AssertFound(string member, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Linq.Expressions; class Sample { " + member + " }";
}
