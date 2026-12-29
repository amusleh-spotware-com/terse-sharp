using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PerCallFactoryRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.PerCallFactory);

    [Theory]
    [InlineData("int Run(string s) => s.AsSpan().IndexOfAny(SearchValues.Create(\"ab\"));", "SearchValues<char>", "SearchValues.Create(\"ab\")")]
    [InlineData("string Run(int n) => string.Format(CultureInfo.InvariantCulture, CompositeFormat.Parse(\"{0}\"), n);", "CompositeFormat", "CompositeFormat.Parse(\"{0}\")")]
    [InlineData("bool Run(string s) { var known = new[] { \"a\", \"b\" }.ToFrozenSet(StringComparer.Ordinal); return known.Contains(s); }", "FrozenSet<string>", "new[] { \"a\", \"b\" }.ToFrozenSet(StringComparer.Ordinal)")]
    [InlineData("int Run(string s) => new Dictionary<string, int> { [\"a\"] = 1 }.ToFrozenDictionary()[s];", "FrozenDictionary<string, int>", "new Dictionary<string, int> { [\"a\"] = 1 }.ToFrozenDictionary()")]
    [InlineData("bool Run(string s) => new Regex(\"a+\", RegexOptions.Compiled).IsMatch(s);", "Regex", "new Regex(\"a+\", RegexOptions.Compiled)")]
    [InlineData("Regex Pattern => new Regex(\"a+\", RegexOptions.IgnoreCase | RegexOptions.Compiled);", "Regex", "new Regex(\"a+\", RegexOptions.IgnoreCase | RegexOptions.Compiled)")]
    public void Findings_ForTheSameObjectBuiltPerCall_WritesTheSharedField(string member, string type, string built)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));
        var field = "private static readonly " + type + " Shared = " + built;

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal(("builds the same " + type + " on every call", field), (finding.Measured, finding.Fix));
        Assert.Empty(Probe.Errors(Class(field + ";")));
    }

    [Theory]
    [InlineData("string Run(object o) => JsonSerializer.Serialize(o, new JsonSerializerOptions(JsonSerializerDefaults.Web));", "builds options that the framework already keeps as JsonSerializerOptions.Web", "JsonSerializerOptions.Web")]
    [InlineData("string Run(object o) { var options = new JsonSerializerOptions(JsonSerializerDefaults.Web); return JsonSerializer.Serialize(o, options); }", "builds options that the framework already keeps as JsonSerializerOptions.Web", "JsonSerializerOptions.Web")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id, int start) => cache.GetOrAdd(id, _ => start + 1);", "allocates a closure over start on every call, also when the key is there", "cache.GetOrAdd(id, static (key, start) => ..., start)")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id, int a, int b) => cache.GetOrAdd(id, key => key.Length + a + b);", "allocates a closure over a, b on every call, also when the key is there", "cache.GetOrAdd(id, static (key, state) => ..., (a, b))")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id) => cache.GetOrAdd(id, _ => id.Length);", "allocates a closure over id on every call, also when the key is there", "cache.GetOrAdd(id, static key => ...), which reads key instead of id")]
    [InlineData("TimeSpan Run() { var watch = Stopwatch.StartNew(); Console.Write(1); return watch.Elapsed; }", "allocates a Stopwatch that is read in one place", "var watch = Stopwatch.GetTimestamp(), then Stopwatch.GetElapsedTime(watch)")]
    [InlineData("long Run() { var watch = Stopwatch.StartNew(); Console.Write(1); watch.Stop(); return watch.ElapsedMilliseconds; }", "allocates a Stopwatch that is read in one place", "var watch = Stopwatch.GetTimestamp(), then (long)Stopwatch.GetElapsedTime(watch).TotalMilliseconds where it is stopped")]
    [InlineData("List<int> Run(string[] items) { var sizes = new List<int>(); foreach (var item in items) sizes.Add(item.Length); return sizes; }", "grows sizes step by step although items.Length is known", "List<int> sizes = [with(items.Length)]")]
    [InlineData("List<int> Run(IReadOnlyList<string> items) { List<int> sizes = []; foreach (var item in items) { var size = item.Length; sizes.Add(size); } return sizes; }", "grows sizes step by step although items.Count is known", "List<int> sizes = [with(items.Count)]")]
    public void Findings_ForAnObjectTheCallDoesNotNeed_NamesTheCheaperForm(string member, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("static readonly SearchValues<char> Known = SearchValues.Create(\"ab\");")]
    [InlineData("static Regex Pattern { get; } = new Regex(\"a+\", RegexOptions.Compiled);")]
    [InlineData("static readonly Regex Pattern; static Sample() { var built = new Regex(\"a+\", RegexOptions.Compiled); Pattern = built; Console.Write(new Regex(\"b\", RegexOptions.Compiled)); }")]
    [InlineData("readonly Regex pattern; Sample() { pattern = new Regex(\"a+\", RegexOptions.Compiled); }")]
    [InlineData("Regex? pattern; bool Run(string s) => (pattern ??= new Regex(\"a+\", RegexOptions.Compiled)).IsMatch(s);")]
    [InlineData("static readonly Lazy<Regex> Pattern = new Lazy<Regex>(() => new Regex(\"a+\", RegexOptions.Compiled));")]
    [InlineData("static Regex Build() => new Regex(\"a+\", RegexOptions.Compiled);")]
    [InlineData("static Regex Build() { var built = new Regex(\"a+\", RegexOptions.Compiled); return built; }")]
    [InlineData("static void Main() => Console.Write(new Regex(\"a+\", RegexOptions.Compiled).IsMatch(\"a\"));")]
    [InlineData("bool Run(string s, string pattern) => new Regex(pattern, RegexOptions.Compiled).IsMatch(s);")]
    [InlineData("bool Run(string s) => new Regex(\"a+\", RegexOptions.IgnoreCase).IsMatch(s);")]
    [InlineData("int Run(string s, string known) => s.AsSpan().IndexOfAny(SearchValues.Create(known));")]
    [InlineData("int Run(string[] names) => names.ToFrozenSet().Count;")]
    [InlineData("bool Run(string s) => new[] { \"a\" }.ToFrozenSet(StringComparer.CurrentCulture).Contains(s);")]
    [InlineData("JsonSerializerOptions Run() => new JsonSerializerOptions(JsonSerializerDefaults.Web);")]
    [InlineData("string Run(object o) { var options = new JsonSerializerOptions(JsonSerializerDefaults.Web); options.WriteIndented = true; return JsonSerializer.Serialize(o, options); }")]
    [InlineData("string Run(object o) => JsonSerializer.Serialize(o, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });")]
    [InlineData("void Take(JsonSerializerOptions options) { } void Run() => Take(new JsonSerializerOptions(JsonSerializerDefaults.Web));")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id) => cache.GetOrAdd(id, key => key.Length);")]
    [InlineData("int start; int Run(ConcurrentDictionary<string, int> cache, string id, int more) => cache.GetOrAdd(id, _ => start + more);")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id) { var made = 0; return cache.GetOrAdd(id, _ => ++made); }")]
    [InlineData("int Run(ConcurrentDictionary<string, int> cache, string id) { const int Start = 1; return cache.GetOrAdd(id, _ => Start); }")]
    [InlineData("void Run() { var watch = Stopwatch.StartNew(); Console.Write(watch.Elapsed); Console.Write(watch.Elapsed); }")]
    [InlineData("void Run() { var watch = Stopwatch.StartNew(); Console.Write(watch.Elapsed); watch.Restart(); }")]
    [InlineData("Stopwatch Run() { var watch = Stopwatch.StartNew(); Console.Write(watch.Elapsed); return watch; }")]
    [InlineData("List<int> Run(IEnumerable<int> items) { var kept = new List<int>(); foreach (var item in items) kept.Add(item); return kept; }")]
    [InlineData("List<int> Run(int[] items) { var kept = new List<int>(); foreach (var item in items) { if (item > 1) kept.Add(item); } return kept; }")]
    [InlineData("List<int> Run(int[] items) { var kept = new List<int>(); foreach (var item in items) { if (item > 1) continue; kept.Add(item); } return kept; }")]
    [InlineData("List<int> Run(int[] items) { var kept = new List<int>(8); foreach (var item in items) kept.Add(item); return kept; }")]
    [InlineData("List<int> Run() { var kept = new List<int>(); foreach (var item in new[] { 1, 2 }) kept.Add(item); return kept; }")]
    [InlineData("List<int> Run(List<int> items) { var kept = new List<int>(); items.Add(1); foreach (var item in items) kept.Add(item); return kept; }")]
    [InlineData("List<int> Run() { var kept = new List<int>(); var items = new[] { 1, 2 }; foreach (var item in items) kept.Add(item); return kept; }")]
    [InlineData("int[] Load() => []; List<int> Run() { var kept = new List<int>(); foreach (var item in Load()) kept.Add(item); return kept; }")]
    public void Findings_ForAnObjectBuiltOnceOrFromInput_IsSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    [Fact]
    public void Findings_BeforeCollectionArguments_OfferTheConstructor()
    {
        const string Member = "List<int> Run(int[] items) { var kept = new List<int>(); foreach (var item in items) kept.Add(item); return kept; }";
        var finding = Assert.Single((Probe with { Language = LanguageVersion.CSharp12 }).Findings(Class(Member)));

        Assert.Equal("var kept = new List<int>(items.Length)", finding.Fix);
    }

    private static string Class(string members) =>
        "using System; using System.Buffers; using System.Collections.Concurrent; using System.Collections.Frozen; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.Text; using System.Text.Json; using System.Text.RegularExpressions; public class Sample { " + members + " }";
}
