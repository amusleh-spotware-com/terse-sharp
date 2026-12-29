using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CopyToLookRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.CopyToLook);

    [Theory]
    [InlineData("bool Run(string s) => ", "s.Substring(1) == \"abc\"", "builds the string s.Substring(1) only to read it", "s.AsSpan(1).SequenceEqual(\"abc\")")]
    [InlineData("bool Run(string s) => ", "\"abc\" != s.Trim()", "builds the string s.Trim() only to read it", "!s.AsSpan().Trim().SequenceEqual(\"abc\")")]
    [InlineData("bool Run(string s) => ", "s.Substring(1, 3).StartsWith(\"a\")", "builds the string s.Substring(1, 3) only to read it", "s.AsSpan(1, 3).StartsWith(\"a\", StringComparison.CurrentCulture)")]
    [InlineData("bool Run(string s) => ", "s.Substring(1).Contains(\"a\")", "builds the string s.Substring(1) only to read it", "s.AsSpan(1).Contains(\"a\", StringComparison.Ordinal)")]
    [InlineData("int Run(string s) => ", "s.TrimEnd().Length", "builds the string s.TrimEnd() only to read it", "s.AsSpan().TrimEnd().Length")]
    [InlineData("int Run(string s) => ", "s.Substring(1).IndexOf('a')", "builds the string s.Substring(1) only to read it", "s.AsSpan(1).IndexOf('a')")]
    [InlineData("bool Run(string s) => ", "s.Substring(1).Equals(\"a\")", "builds the string s.Substring(1) only to read it", "s.AsSpan(1).SequenceEqual(\"a\")")]
    [InlineData("bool Run(string s) => ", "s.Trim('x').Equals(\"a\", StringComparison.OrdinalIgnoreCase)", "builds the string s.Trim('x') only to read it", "s.AsSpan().Trim('x').Equals(\"a\", StringComparison.OrdinalIgnoreCase)")]
    [InlineData("int Run(string s) => ", "s.Split(',').Length", "builds every part of s only to count them", "(s.AsSpan().Count(',') + 1)")]
    [InlineData("int Run(string s) => ", "s.Split(\", \").Length", "builds every part of s only to count them", "(s.AsSpan().Count(\", \") + 1)")]
    [InlineData("string Run(string s) => ", "s.Split(',')[0]", "builds every part of s to use one", "(s.IndexOf(',') is var cut and >= 0 ? s[..cut] : s)")]
    [InlineData("string Run(string s) => ", "s.Split(\"--\")[0]", "builds every part of s to use one", "(s.IndexOf(\"--\", StringComparison.Ordinal) is var cut and >= 0 ? s[..cut] : s)")]
    [InlineData("string Run(string s) => ", "s.Split('/')[^1]", "builds every part of s to use one", "s[(s.LastIndexOf('/') + 1)..]")]
    [InlineData("bool Run(Dictionary<string, int> d, ReadOnlySpan<char> name) => ", "d.TryGetValue(name.ToString(), out _)", "builds the string name.ToString() only to look it up in d", "d.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out _)")]
    [InlineData("int Run(Dictionary<string, int> d, ReadOnlySpan<char> name) => ", "d[name.ToString()]", "builds the string name.ToString() only to look it up in d", "d.GetAlternateLookup<ReadOnlySpan<char>>()[name]")]
    [InlineData("bool Run(HashSet<string> d, Span<char> name) => ", "d.Contains(name.ToString())", "builds the string name.ToString() only to look it up in d", "d.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name)")]
    [InlineData("bool Run(char c) => ", "c >= '0' && c <= '9'", "tests c for a digit with two comparisons", "char.IsAsciiDigit(c)")]
    [InlineData("bool Run(char c) => ", "'0' <= c && '9' >= c", "tests c for a digit with two comparisons", "char.IsAsciiDigit(c)")]
    public void Findings_ForTextCopiedToLook_NamesACopyFreeFormThatCompiles(string head, string code, string measured, string fix)
    {
        var source = Class(head + code + ";");
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
        Assert.Empty(Probe.Errors(Class(head + fix + ";")));
    }

    [Fact]
    public void Findings_ForADigitTestInsideAChain_ReportsItOnce() =>
        Assert.Equal(["tests c for a digit with two comparisons"], Probe.Measured(Class("bool Run(bool first, char c) => first && c >= '0' && c <= '9';")));

    [Theory]
    [InlineData("string Run(string s) => s.Split(',')[1];", "var span = s.AsSpan(); Span<Range> parts = stackalloc Range[3]; span.Split(parts, ',') returns how many parts there are, and span[parts[1]] is this one")]
    [InlineData("string Run(string span) => span.Split(',')[1];", "var span2 = span.AsSpan(); Span<Range> parts = stackalloc Range[3]; span2.Split(parts, ',') returns how many parts there are, and span2[parts[1]] is this one")]
    [InlineData("string Next() => \"\"; string Run() => Next().Split('/')[^1];", "var whole = Next(); whole[(whole.LastIndexOf('/') + 1)..]")]
    [InlineData("int Run(string s, int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; return i; }", "var found = s.AsSpan(i).IndexOfAnyExceptWhiteSpace(); i = found < 0 ? s.Length : i + found")]
    [InlineData("int Run(ReadOnlySpan<char> s, int i) { while (i < s.Length && !char.IsWhiteSpace(s[i])) { ++i; } return i; }", "var found = s[i..].IndexOfAnyWhiteSpace(); i = found < 0 ? s.Length : i + found")]
    [InlineData("int Run(string s) { var sum = 0; foreach (var part in s.Split(',')) sum += int.Parse(part); return sum; }", "var span = s.AsSpan(); foreach (var range in span.Split(',')), and read span[range]")]
    [InlineData("int Run(string s) { var sum = 0; foreach (var part in s.Split(',')) { if (part == \"a\" || part.Length == 2 || part[0] == 'b') sum++; } return sum; }", "var span = s.AsSpan(); foreach (var range in span.Split(',')), and read span[range]")]
    public void Findings_ForAShapeThatNeedsStatements_WritesThem(string member, string fix)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal([fix], Probe.Findings(Class(member)).Select(static finding => finding.Fix));
    }

    [Theory]
    [InlineData("string Run(string s) => s.Substring(1);")]
    [InlineData("string Run(string s) => s.Trim().ToUpperInvariant();")]
    [InlineData("bool Run(string s) => s.Substring(1) == null;")]
    [InlineData("bool Run(string s, object other) => s.Substring(1).Equals(other);")]
    [InlineData("bool Run(string? s) => s?.Substring(1) == \"a\";")]
    [InlineData("bool Run(string s, char[] trimmed) => s.Trim(trimmed).Length == 0;")]
    [InlineData("async Task<bool> Run(string s, Task<string> other) => s.Substring(1) == await other;")]
    [InlineData("Expression<Func<string, bool>> Run() => s => s.Substring(1) == \"a\";")]
    [InlineData("string[] Run(string s) => s.Split(',');")]
    [InlineData("string Run(string s, int i) => s.Split(',')[i];")]
    [InlineData("int Run(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries).Length;")]
    [InlineData("string Run(string s) => s.Split(\"--\")[^1];")]
    [InlineData("void Run(string s, List<string> kept) { foreach (var part in s.Split(',')) kept.Add(part); }")]
    [InlineData("void Run(string s, List<Func<int>> kept) { foreach (var part in s.Split(',')) kept.Add(() => part.Length); }")]
    [InlineData("async Task Run(string s) { foreach (var part in s.Split(',')) { await Task.Delay(1); Console.Write(part.Length); } }")]
    [InlineData("void Run(string s) { foreach (var part in s.Split(',')) Console.Write(part.Trim('x')); }")]
    [InlineData("bool Run(IDictionary<string, int> d, ReadOnlySpan<char> name) => d.ContainsKey(name.ToString());")]
    [InlineData("bool Run(List<string> d, ReadOnlySpan<char> name) => d.Contains(name.ToString());")]
    [InlineData("void Run(Dictionary<string, int> d, ReadOnlySpan<char> name) => d[name.ToString()] = 1;")]
    [InlineData("bool Run(Dictionary<string, int> d, int name) => d.ContainsKey(name.ToString());")]
    [InlineData("bool Run(int c) => c >= '0' && c <= '9';")]
    [InlineData("bool Run(char a, char b) => a >= '0' && b <= '9';")]
    [InlineData("char Next() => 'a'; bool Run() => Next() >= '0' && Next() <= '9';")]
    [InlineData("int Run(string s, int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) { i++; Console.Write(i); } return i; }")]
    [InlineData("int Run(string s, int i, int j) { while (i < s.Length && char.IsWhiteSpace(s[j])) i++; return i; }")]
    public void Findings_ForTextThatIsKeptOrCannotBeASpan_IsSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    [Theory]
    [InlineData("async Task<string> Run(string s) { await Task.Yield(); return s.Split(',')[1]; }")]
    [InlineData("bool Run(Dictionary<string, int> d, ReadOnlySpan<char> name) => d.ContainsKey(name.ToString());")]
    public void Findings_BeforeCSharpThirteen_DoNotOfferASpanTheLanguageRefuses(string member)
    {
        Assert.Empty((Probe with { Language = LanguageVersion.CSharp12 }).Measured(Class(member)));
        Assert.Single(Probe.Measured(Class(member)));
    }

    private const string CoreWithoutRanges = """
        #nullable disable
        namespace System
        {
            public class Object { }
            public abstract class ValueType { }
            public abstract class Enum : ValueType { }
            public abstract class Array { }
            public class Attribute { }
            public struct Void { }
            public struct Boolean { }
            public struct Char { }
            public struct Int32 { }
            public sealed class String
            {
                public string[] Split(char separator) => null;
                public int IndexOf(char value) => 0;
                public int LastIndexOf(char value) => 0;
                public string Substring(int start) => null;
                public string Substring(int start, int length) => null;
            }
        }
        """;

    [Theory]
    [InlineData("s.Split(',')[0]", "(s.IndexOf(',') is var cut and >= 0 ? s.Substring(0, cut) : s)")]
    [InlineData("s.Split('/')[^1]", "s.Substring(s.LastIndexOf('/') + 1)")]
    public void Findings_ForAFrameworkWithoutRanges_OfferSubstring(string code, string fix)
    {
        var older = Probe with { References = [], Others = [CoreWithoutRanges] };

        Assert.Equal([fix], older.Findings("#nullable disable\npublic class Sample { string Run(string s) => " + code + "; }").Select(static finding => finding.Fix));
    }

    private static string Class(string members) =>
        "using System; using System.Collections.Generic; using System.Linq.Expressions; using System.Threading.Tasks; public class Sample { " + members + " }";
}
