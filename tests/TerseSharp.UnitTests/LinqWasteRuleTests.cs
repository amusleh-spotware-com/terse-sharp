using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LinqWasteRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.LinqWaste);

    [Theory]
    [InlineData("int Run(IEnumerable<int> items) => ", "items.ToList().Count", "copies items only to use Count of the copy", "items.Count()")]
    [InlineData("int Run(List<int> items) => ", "items.ToArray().Length", "copies items only to use Length of the copy", "items.Count")]
    [InlineData("int Run(string[] items) => ", "items.ToList().Count()", "copies items only to use Count of the copy", "items.Length")]
    [InlineData("bool Run(IEnumerable<int> items) => ", "items.Where(x => x > 1).ToList().Any()", "copies items.Where(x => x > 1) only to use Any of the copy", "items.Where(x => x > 1).Any()")]
    [InlineData("int Run(IEnumerable<int> items) => ", "items.ToList().First(x => x > 1)", "copies items only to use First of the copy", "items.First(x => x > 1)")]
    [InlineData("int[] Run(IEnumerable<int> items) => ", "items.ToList().ToArray()", "copies items only to use ToArray of the copy", "items.ToArray()")]
    [InlineData("IEnumerable<int> Run(int[] items) => ", "items.OrderBy(x => -x).ThenBy(x => x % 2).Where(x => x > 1)", "sorts items that Where then drops", "items.Where(x => x > 1).OrderBy(x => -x).ThenBy(x => x % 2)")]
    [InlineData("IEnumerable<int> Run(int[] items) => ", "items.OrderBy(x => x)", "OrderBy is given the item itself as the key", "items.Order()")]
    [InlineData("IEnumerable<string> Run(string[] items) => ", "items.OrderByDescending(x => x, StringComparer.Ordinal)", "OrderByDescending is given the item itself as the key", "items.OrderDescending(StringComparer.Ordinal)")]
    [InlineData("IEnumerable<string> Run(string[] items) => ", "items.GroupBy(x => x.Length).Select(g => g.First())", "builds every group only to take its first item", "items.DistinctBy(x => x.Length)")]
    [InlineData("Dictionary<int, int> Run(string[] items) => ", "items.GroupBy(x => x.Length).ToDictionary(g => g.Key, g => g.Count())", "builds every group only to take its count", "items.CountBy(x => x.Length).ToDictionary()")]
    [InlineData("Dictionary<int, string> Run(IReadOnlyDictionary<int, string> items) => ", "items.ToDictionary(p => p.Key, p => p.Value)", "takes apart pairs that ToDictionary() copies whole", "items.ToDictionary()")]
    public void Findings_ForAPassTooMany_NamesTheOnePassFormThatCompiles(string head, string code, string measured, string fix)
    {
        var source = Class(head + code + ";");
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
        Assert.Empty(Probe.Errors(Class(head + fix + ";")));
    }

    [Theory]
    [InlineData("IEnumerable<int> Run(int[] items) => items\n.Where(x => x > 1)\n.OrderBy(x => x);", "OrderBy is given the item itself as the key", ".Order()")]
    [InlineData("IEnumerable<int> Run(int[] items) => items\n.OrderBy(x => -x)\n.Where(x => x > 1);", "sorts items that Where then drops", ".Where(x => x > 1) in front of the first sort of the chain")]
    [InlineData("int Run(List<int> items) => items.ToList().Where(x => x > 1).Count();", "copies items only to use Where of the copy", "items.Where(x => x > 1)")]
    [InlineData("void Run(List<int> items) => items.ToList().ForEach(x => Console.Write(x));", "copies items only to use ForEach of the copy", "foreach (var x in items)")]
    [InlineData("int Run(List<int> items) { var sum = 0; foreach (var item in items.ToList()) sum += item; return sum; }", "copies items only to loop over the copy", "foreach (var item in items)")]
    [InlineData("List<int> Run(int[] items) { var kept = new List<int>(); foreach (int item in items.Where(x => x > 1).ToArray()) kept.Add(item); return kept; }", "copies items.Where(x => x > 1) only to loop over the copy", "foreach (int item in items.Where(x => x > 1))")]
    [InlineData("IEnumerable<string> Run(string[] items) => items.GroupBy(x => x.Length).Select(g => g.Key + \":\" + g.Count());", "builds every group only to take its count", "items.CountBy(x => x.Length), whose pairs hold the key and the count as Key and Value")]
    [InlineData("void Run(string path) { foreach (var line in File.ReadAllLines(path)) Console.Write(line); }", "loads everything File.ReadAllLines(path) returns before the loop starts", "File.ReadLines(path)")]
    [InlineData("void Run(string path) { foreach (var file in Directory.GetFiles(path, \"*.cs\")) Console.Write(File.ReadAllText(file).Length); }", "loads everything Directory.GetFiles(path, \"*.cs\") returns before the loop starts", "Directory.EnumerateFiles(path, \"*.cs\")")]
    [InlineData("async Task Run(IEnumerable<Task<int>> work) { var tasks = new List<Task<int>>(work); while (tasks.Count > 0) { var done = await Task.WhenAny(tasks); tasks.Remove(done); Console.Write(await done); } }", "asks Task.WhenAny about every remaining task again on each round", "await foreach (var done in Task.WhenEach(tasks))")]
    public void Findings_ForALoopOrAChain_NamesTheDirectForm(string member, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("void Run(Pair[] pairs, List<Pair> known) { ", "foreach (var pair in pairs) Console.Write(", "known.FirstOrDefault(x => x.Key == pair.Key)", "byKey[pair.Key].FirstOrDefault()", "x => x.Key")]
    [InlineData("void Run(int[] keys, IReadOnlyList<Pair> known) { ", "foreach (var key in keys) Console.Write(", "known.Any(x => key == x.Key)", "byKey.Contains(key)", "x => x.Key")]
    [InlineData("void Run(int[] keys, Pair[] known) { ", "for (var i = 0; i < keys.Length; i++) Console.Write(", "known.Single(x => x.Key == keys[i])", "byKey[keys[i]].Single()", "x => x.Key")]
    [InlineData("void Run(string[] names, IEnumerable<Pair> known) { ", "foreach (var name in names) Console.Write(", "known.First(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))", "byName[name].First()", "x => x.Name, StringComparer.OrdinalIgnoreCase")]
    [InlineData("void Run(string[] names) { var known = Load(); ", "foreach (var name in names) Console.Write(", "known.Exists(x => x.Name == name)", "byName.Contains(name)", "x => x.Name")]
    public void Findings_ForAListSearchedByKeyInALoop_OfferALookupThatCompiles(string head, string loop, string search, string asked, string selector)
    {
        const string Tail = " List<Pair> Load() => []; record Pair(int Key, int Value, string Name);";
        var lookup = asked[..asked.IndexOfAny(['.', '['])];
        var built = "var " + lookup + " = known.ToLookup(" + selector + ");";
        var source = Class(head + loop + search + "); }" + Tail);
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal(("searches known from its start on every round of the loop", built + " before the loop, and " + asked + " here"), (finding.Measured, finding.Fix));
        Assert.Empty(Probe.Errors(Class(head + built + loop + asked + "); }" + Tail)));
    }

    [Theory]
    [InlineData("int Run(int[] keys, List<Pair> known) { foreach (var key in keys) { if (known.Any(x => x.Key == key)) continue; return key; } return 0; }")]
    [InlineData("int Run(int[] keys, List<Pair> known) { foreach (var key in keys) { if (known.Any(x => x.Key == key)) return key; } return 0; }")]
    public void Findings_ForASearchThatDecidesWhetherTheLoopGoesOn_AreReported(string member) =>
        Assert.Single(Probe.Findings(Class(member + " record Pair(int Key, int Value, string Name);")));

    [Theory]
    [InlineData("void Run(int[] keys, List<Pair> known, int wanted) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == wanted)); }")]
    [InlineData("void Run(int[] keys, List<Pair> known) { foreach (var key in keys) if (!known.Any(x => x.Key == key)) known.Add(new(key, key, \"\")); }")]
    [InlineData("void Keep(List<Pair> all) { } void Run(int[] keys, List<Pair> known) { foreach (var key in keys) { Console.Write(known.Any(x => x.Key == key)); Keep(known); } }")]
    [InlineData("void Run(int[] keys, List<Pair> known) { foreach (var key in keys) { Console.Write(known.Any(x => x.Key == key)); known = [.. known.Skip(1)]; } }")]
    [InlineData("void Run(int[] keys, List<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key > key)); }")]
    [InlineData("void Run(int[] keys, List<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == key && x.Value > 1)); }")]
    [InlineData("void Run(int[] keys, List<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == x.Value)); }")]
    [InlineData("void Run(int[] keys, IQueryable<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == key)); }")]
    [InlineData("void Run(int[] keys, ConcurrentQueue<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == key)); }")]
    [InlineData("void Run(int[] keys) { Pair[] known = [new(1, 2, \"a\"), new(2, 3, \"b\")]; foreach (var key in keys) Console.Write(known.Any(x => x.Key == key)); }")]
    [InlineData("void Run(int[] keys) { foreach (var key in keys) { var known = new List<Pair>(); Console.Write(known.Any(x => x.Key == key)); } }")]
    [InlineData("void Run(int key, List<Pair> known) => Console.Write(known.Any(x => x.Key == key));")]
    [InlineData("int Run(int[] keys, List<Pair> known) { foreach (var key in keys) if (key > 3) return known.First(x => x.Key == key).Value; return 0; }")]
    [InlineData("int Run(int[] keys, List<Pair> known) { var found = 0; foreach (var key in keys) if (key > 3) { found = known.First(x => x.Key == key).Value; break; } return found; }")]
    [InlineData("void Run(string[] keys, List<Open> known) { foreach (var key in keys) { var hit = known.FirstOrDefault(x => x.Name == key); hit?.Name = \"\"; } } class Open { public string Name = \"\"; }")]
    [InlineData("void Run(int[] keys, List<Open> known) { foreach (var key in keys) known.First(x => x.Count == key).Count++; } class Open { public int Count; }")]
    [InlineData("void Run(int?[] keys, List<Pair> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Key == key)); }")]
    [InlineData("void Run(string[] keys, List<Open> known) { foreach (var key in keys) if (known.Find(x => x.Name == key) is { } hit) hit.Name = \"\"; } class Open { public string Name = \"\"; }")]
    [InlineData("void Run(int key, List<Pair> known) { foreach (var item in known.First(x => x.Key == key).Name) Console.Write(item); }")]
    [InlineData("void Run(Sample[] keys, List<Held> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Of == key)); } record Held(Sample Of);")]
    [InlineData("void Run(double[] keys, List<Held> known) { foreach (var key in keys) Console.Write(known.Any(x => x.Of == key)); } record Held(double Of);")]
    public void Findings_ForASearchALookupCannotReplace_IsSilent(string member)
    {
        var source = Class(member + " record Pair(int Key, int Value, string Name);");

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    [Theory]
    [InlineData("void Run(List<int> items) { foreach (var item in items.ToList()) items.Remove(item); }")]
    [InlineData("void Run(List<int> items) { foreach (var item in items.ToArray()) items.Remove(item); }")]
    [InlineData("void Drop(int item) { } void Run(List<int> items) { foreach (var item in items.ToList()) Drop(item); }")]
    [InlineData("void Run(List<int> items, List<int> same) { foreach (var item in items.ToList()) same.Remove(item); }")]
    [InlineData("void Run(List<int> items, Action<int> act) { foreach (var item in items.ToList()) act(item); }")]
    [InlineData("void Run(List<Sample> items) { foreach (var item in items.ToList()) item.Parent = null; } Sample? Parent { get; set; }")]
    [InlineData("readonly List<int> items = []; void Run() { foreach (var item in items.ToList()) Console.Write(item); }")]
    [InlineData("void Run(ConcurrentQueue<int> items) { foreach (var item in items.ToList()) Console.Write(item); }")]
    [InlineData("async Task Run(int[] ids) { foreach (var task in ids.Select(id => Task.Delay(id)).ToList()) await task; }")]
    [InlineData("void Run(int[] ids) { foreach (var task in ids.Select(id => Task.Delay(id)).ToList()) task.Wait(); }")]
    [InlineData("void Drop(int item) { } void Run(List<int> items) => items.ToList().ForEach(Drop);")]
    [InlineData("IEnumerable<int> Run(List<int> items) => items.ToList().Where(x => x > 1);")]
    [InlineData("int Load(int id) => id; bool Run(int[] ids) => ids.Select(Load).ToList().Any();")]
    [InlineData("int Run(IQueryable<int> items) => items.ToList().Count;")]
    [InlineData("bool Run(IQueryable<int> items) => items.AsEnumerable().ToList().Any();")]
    [InlineData("List<int> Run(IEnumerable<int> items) => items.ToList();")]
    [InlineData("IEnumerable<int> Run(IQueryable<int> items) => items.OrderBy(x => x).Where(x => x > 1);")]
    [InlineData("IEnumerable<int> Run(int[] items) => items.OrderBy(x => -x).Where((x, i) => i > 1);")]
    [InlineData("IEnumerable<int> Run(int[] items) { var seen = new HashSet<int>(); return items.OrderBy(x => -x).Where(x => seen.Add(x % 2)); }")]
    [InlineData("IEnumerable<int> Run(int[] items) => items.Where(x => x > 1).OrderBy(x => -x);")]
    [InlineData("int Run(int[] items) => items.OrderBy(x => -x).First();")]
    [InlineData("IEnumerable<int> Run(Sample[] items) => items.GroupBy(x => x.Name).Select(g => g.Count()); string? Name { get; set; }")]
    [InlineData("IEnumerable<int> Run(string[] items) => items.GroupBy(x => x.Length).Select(g => g.Count(x => x.Length > 1));")]
    [InlineData("IEnumerable<string> Run(string[] items) => items.GroupBy(x => x.Length).Select(g => g.First() + g.Count());")]
    [InlineData("Dictionary<int, string> Run(IReadOnlyDictionary<int, string> items) => items.ToDictionary(p => p.Key + 1, p => p.Value);")]
    [InlineData("Dictionary<int, int> Run(Pair[] items) => items.ToDictionary(p => p.Key, p => p.Value); record Pair(int Key, int Value);")]
    [InlineData("void Run(string path) { foreach (var line in File.ReadAllLines(path)) File.AppendAllText(path, line); }")]
    [InlineData("void Run(string path) { foreach (var file in Directory.GetFiles(path)) File.Delete(file); }")]
    [InlineData("void Keep(string file) { } void Run(string path) { foreach (var file in Directory.GetFiles(path)) Keep(file); }")]
    [InlineData("void Run(string path) { foreach (var file in Directory.GetFiles(path)) { using var writer = new StreamWriter(file + \".bak\"); } }")]
    [InlineData("async Task Run(Queue<Task> more) { var tasks = new List<Task>(more); while (tasks.Count > 0) { var done = await Task.WhenAny(tasks); tasks.Remove(done); tasks.Add(more.Dequeue()); } }")]
    [InlineData("async Task Run(List<Task> tasks) { while (tasks.Count > 0) { var done = await Task.WhenAny(tasks); tasks.Remove(done); } }")]
    [InlineData("async Task<int> Run(IEnumerable<Task> work) { var tasks = new List<Task>(work); while (tasks.Count > 0) { var done = await Task.WhenAny(tasks); tasks.Remove(done); if (done.IsFaulted) break; } return tasks.Count; }")]
    public void Findings_ForASnapshotOrAQuery_IsSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string members) =>
        "using System; using System.Collections.Concurrent; using System.Collections.Generic; using System.IO; using System.Linq; using System.Threading.Tasks; public class Sample { " + members + " }";
}
