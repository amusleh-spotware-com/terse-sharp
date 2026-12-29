using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class IgnoredOrWrongValueRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.IgnoredOrWrongValue);

    [Theory]
    [InlineData("void Run(DateTime date) { date.AddDays(1); }", "ignores the result of date.AddDays(1)", "date = date.AddDays(1)")]
    [InlineData("void Run(DateTimeOffset date) { date.AddDays(1); }", "ignores the result of date.AddDays(1)", "date = date.AddDays(1)")]
    [InlineData("void Run(DateOnly day) { day.AddDays(1); }", "ignores the result of day.AddDays(1)", "day = day.AddDays(1)")]
    [InlineData("void Run(TimeOnly time) { time.AddHours(1); }", "ignores the result of time.AddHours(1)", "time = time.AddHours(1)")]
    [InlineData("void Run(TimeSpan span) { span.Add(span); }", "ignores the result of span.Add(span)", "span = span.Add(span)")]
    [InlineData("void Run(string text) { text.Trim(); }", "ignores the result of text.Trim()", "text = text.Trim()")]
    [InlineData("void Run(string? text) { text?.Trim(); }", "ignores the result of text?.Trim()", "use the value it returns, or delete the call")]
    [InlineData("void Run(ImmutableList<int> items) { items.Add(1); }", "ignores the result of items.Add(1)", "items = items.Add(1)")]
    [InlineData("void Run(IImmutableList<int> items) { items.Add(1); }", "ignores the result of items.Add(1)", "items = items.Add(1)")]
    [InlineData("void Run(List<DateTime> dates) { foreach (var date in dates) { date.AddDays(1); } }", "ignores the result of date.AddDays(1)", "use the value it returns, or delete the call")]
    [InlineData("void Run() { DateTime.UtcNow.AddDays(1); }", "ignores the result of DateTime.UtcNow.AddDays(1)", "use the value it returns, or delete the call")]
    [InlineData("void Run(DateTime date) => date.AddDays(1);", "ignores the result of date.AddDays(1)", "date = date.AddDays(1)")]
    public void Findings_ForADroppedResult_NameTheCallAndTheAssignment(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run(DateTime date) { _ = date.AddDays(1); }")]
    [InlineData("DateTime Run(DateTime date) { date = date.AddDays(1); return date; }")]
    [InlineData("void Run(ImmutableHashSet<int>.Builder items) { items.Add(1); }")]
    [InlineData("void Run(HashSet<int> items) { items.Add(1); }")]
    [InlineData("void Run(string text, char[] target) { text.TryCopyTo(target); }")]
    [InlineData("void Run(string text) { try { text.Substring(3); } catch (ArgumentOutOfRangeException) { } }")]
    [InlineData("Action Run(string text) => () => { text.Substring(3); };")]
    [InlineData("void Run(ImmutableQueue<int> items) { items.Dequeue(out var first); }")]
    [InlineData("void Run(DateTime date, string format) { date.ToString(format); }")]
    [InlineData("void Run(string text) { text.Any(); }")]
    [InlineData("DateTime Run(DateTime date) => date.AddDays(1);")]
    public void Findings_ForACallThatDoesSomethingElseOrIsUsed_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("double Run(int done, int total) => done / total;", "done / total drops its fraction before it becomes a double", "(double)done / total")]
    [InlineData("decimal Run(long left, int right) { decimal share = (left / right); return share; }", "left / right drops its fraction before it becomes a decimal", "(decimal)left / right")]
    [InlineData("float Run(int left, int right, float scale) => left / right * scale;", "left / right drops its fraction before it becomes a float", "(float)left / right")]
    [InlineData("double Run(int done, int total) => (double)(done / total);", "done / total drops its fraction before it becomes a double", "(double)done / total")]
    [InlineData("double? Run(int left, int right) => left * 100 / right;", "left * 100 / right drops its fraction before it becomes a double", "(double)(left * 100) / right")]
    [InlineData("decimal Run() => (decimal)1.23456789012345678;", "(decimal)1.23456789012345678 goes through a double, which is exact to 15 digits only", "write 1.23456789012345678m")]
    [InlineData("decimal Run() => (decimal)0.1234567891f;", "(decimal)0.1234567891f goes through a float, which is exact to 7 digits only", "write 0.1234567891m")]
    public void Findings_ForALostFraction_NameTheTypeThatCameTooLate(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("int Run(int left, int right) => left / right;")]
    [InlineData("double Run(double left, int right) => left / right;")]
    [InlineData("double Run(int left, int right) => (double)left / right;")]
    [InlineData("double Run() => 60 / 5;")]
    [InlineData("(double, double) Run(int index, int columns) => (index % columns, index / columns);")]
    [InlineData("IQueryable<double> Run(IQueryable<int> items) => items.Select(item => (double)(item / 2));")]
    [InlineData("decimal Run() => (decimal)0.1;")]
    [InlineData("decimal Run() => (decimal)1_000.5;")]
    [InlineData("decimal Run() => (decimal)0.10000000000000000000;")]
    [InlineData("decimal Run() => (decimal)0.000123456789012345;")]
    [InlineData("decimal Run() => (decimal)1234567f;")]
    [InlineData("int Column(int index, int columns) => index % columns; double Run(int index, int columns, double height) => index / columns * height;")]
    [InlineData("decimal Run() => 1.23456789012345678m;")]
    public void Findings_ForAnExactOrIntendedNumber_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Run(List<int> items) { foreach (var item in items) { if (item > 1) items.Remove(item); } }", "items.Remove changes items while the foreach reads it", "loop over items.ToArray(), or collect the changes and apply them after the loop")]
    [InlineData("void Run(Dictionary<int, int> map) { foreach (var pair in map) map.Add(pair.Key + 1, 1); }", "map.Add changes map while the foreach reads it", "loop over map.ToArray(), or collect the changes and apply them after the loop")]
    [InlineData("void Run(List<int> items) { foreach (var item in items) { switch (item) { case 1: items.Remove(item); break; } } }", "items.Remove changes items while the foreach reads it", "loop over items.ToArray(), or collect the changes and apply them after the loop")]
    public void Findings_ForACollectionChangedInItsOwnLoop_NameIt(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run(List<int> items) { foreach (var item in items.ToList()) items.Remove(item); }")]
    [InlineData("void Run(List<int> items) { foreach (var item in items) { if (item > 1) { items.Remove(item); break; } } }")]
    [InlineData("void Run(List<int> items) { foreach (var item in items) { if (items.Remove(item)) return; } }")]
    [InlineData("bool Run(List<int> items) { foreach (var item in items) { return items.Remove(item); } return false; }")]
    [InlineData("void Run(Dictionary<int, int> map) { foreach (var pair in map) map.Remove(pair.Key); }")]
    [InlineData("void Run(HashSet<int> items) { foreach (var item in items) items.Remove(item); }")]
    [InlineData("void Run(List<int> items, List<int> others) { foreach (var item in items) others.Add(item); }")]
    [InlineData("void Run(List<int> items, List<Action> later) { foreach (var item in items) later.Add(() => items.Add(item)); }")]
    [InlineData("void Run(List<int> items) { foreach (var item in items) { items = [.. items]; items.Add(item); } }")]
    public void Findings_ForALoopThatLeavesOrReadsACopy_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("""bool Run(string text) => text.IndexOf("a") > 0;""", """text.IndexOf("a") > 0 misses a match at position 0""", """text.IndexOf("a") >= 0""")]
    [InlineData("bool Run(List<int> items) => 0 < items.IndexOf(3);", "items.IndexOf(3) > 0 misses a match at position 0", "items.IndexOf(3) >= 0")]
    [InlineData("""bool Run(ReadOnlySpan<char> text) => text == "abc";""", """text == "abc" compares memory addresses, not text""", """text.SequenceEqual("abc")""")]
    [InlineData("bool Run(ReadOnlySpan<char> text, string name) => name != text;", "name != text compares memory addresses, not text", "!text.SequenceEqual(name)")]
    [InlineData("bool Run(char[] text, string name) => (ReadOnlySpan<char>)text == name;", "(ReadOnlySpan<char>)text == name compares memory addresses, not text", "((ReadOnlySpan<char>)text).SequenceEqual(name)")]
    [InlineData("""string Run(string root) => Path.Combine(root, "/logs");""", """Path.Combine drops everything before "/logs", which starts with a separator""", "remove the leading separator, or join with Path.Join")]
    [InlineData("""string Run(string root, string name) => Path.Combine(root, $"/{name}");""", """Path.Combine drops everything before $"/{name}", which starts with a separator""", "remove the leading separator, or join with Path.Join")]
    [InlineData("""const string Folder = "/logs"; string Run(string root) => Path.Combine(root, Folder);""", "Path.Combine drops everything before Folder, which starts with a separator", "remove the leading separator, or join with Path.Join")]
    [InlineData("IEnumerable<string> Run(string[] items) => items.OrderBy(item => item.Length).OrderBy(item => item);", "OrderBy sorts again after OrderBy, so the first order only breaks ties", "ThenBy(item => item) in place of OrderBy")]
    [InlineData("IQueryable<string> Run(IQueryable<string> items) => items.OrderBy(item => item.Length).OrderByDescending(item => item);", "OrderByDescending sorts again after OrderBy, so the first order only breaks ties", "ThenByDescending(item => item) in place of OrderByDescending")]
    public void Findings_ForACallThatMeansSomethingElse_NameWhatItDoes(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("bool Run(string text) => text.IndexOf('a') >= 0;")]
    [InlineData("bool Run(string text) => text.IndexOf('a', 1) > 0;")]
    [InlineData("bool Run(string text) => text.LastIndexOf('.') > 0;")]
    [InlineData("bool Run(string text) => text.IndexOf('=') > 0;")]
    [InlineData("""bool Run(string text) => text.IndexOf("://", StringComparison.Ordinal) > 0;""")]
    [InlineData("bool Run(ReadOnlySpan<char> text) => text.IndexOf('=') > 0;")]
    [InlineData("bool Run(string text, char separator) => text.IndexOf(separator) > 0;")]
    [InlineData("int IndexOf(int value) => value; bool Run() => IndexOf(3) > 0;")]
    [InlineData("""bool Run(ReadOnlySpan<char> text) => text is "abc";""")]
    [InlineData("""bool Run(string text) => text == "abc";""")]
    [InlineData("bool Run(ReadOnlySpan<char> text, ReadOnlySpan<char> other) => text == other;")]
    [InlineData("""string Run(string name) => Path.Combine("/var", "logs", name);""")]
    [InlineData("""string Run(string root) => Path.Join(root, "/logs");""")]
    [InlineData("""string Combine(string left, string right) => left + right; string Run() => Combine("a", "/b");""")]
    [InlineData("IEnumerable<string> Run(string[] items) => items.OrderBy(item => item.Length).ThenBy(item => item);")]
    public void Findings_ForACallThatSaysWhatItMeans_AreNone(string member) => AssertSilent(member);

    private static void AssertFinding(string member, string measured, string fix)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertSilent(string member)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Sample(string member) =>
        "using System; using System.Collections.Generic; using System.Collections.Immutable; using System.IO; using System.Linq; class Sample { " + member + " }";
}
